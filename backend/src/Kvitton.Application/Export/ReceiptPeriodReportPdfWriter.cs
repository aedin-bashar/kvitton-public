using System.Globalization;
using Kvitton.Application.Insights;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Kvitton.Application.Export;

internal static class ReceiptPeriodReportPdfWriter
{
    private static readonly CultureInfo Swedish = CultureInfo.GetCultureInfo("sv-SE");

    private const float MaxBarWidth = 210f;

    private const string NeutralBar = "#94A3B8";

    private const int MaxRows = 12;

    static ReceiptPeriodReportPdfWriter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static byte[] Write(
        SpendingPeriod period,
        SpendingSummaryView summary,
        CategoryBreakdownView categories,
        VatInsightsView vat,
        MerchantBreakdownView merchants,
        bool compare)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(vat);
        ArgumentNullException.ThrowIfNull(merchants);

        return Render(period, column =>
        {

            column.Item().Element(section => Summary(section, summary, compare));
            column.Item().Element(section => Categories(section, categories));
            column.Item().Element(section => Vat(section, vat));
            column.Item().Element(section => Merchants(section, merchants));
        });
    }

    public static byte[] WriteEmpty() => Render(null, column => Empty(column, "Inga kvitton att visa."));

    private static byte[] Render(SpendingPeriod? period, Action<ColumnDescriptor> content) =>
        Document
            .Create(document => document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(text => text.FontSize(10).FontColor(Colors.Grey.Darken3));

                page.Header().Element(header => Header(header, period));
                page.Content().PaddingVertical(16).Column(column =>
                {
                    column.Spacing(22);
                    content(column);
                });

                page.Footer().Element(Footer);
            }))
            .GeneratePdf();

    private static void Header(IContainer container, SpendingPeriod? period) =>
        container.Column(column =>
        {
            column.Item().Text("Kvitton — Periodrapport")
                .FontSize(18).Bold().FontColor(Colors.Teal.Darken2);
            column.Item().Text(period is null ? "Alla perioder" : $"{Day(period.From)} – {Day(period.To)}")
                .FontSize(11).FontColor(Colors.Grey.Darken1);
            column.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
        });

    private static void Summary(IContainer container, SpendingSummaryView summary, bool compare) =>
        container.Column(column =>
        {
            Heading(column, "Sammanfattning");

            if (summary.ReceiptCount == 0)
            {
                Empty(column);
                return;
            }

            Fact(column, "Totalt spenderat", Money(summary.TotalSpent, summary.CurrencyCode));
            Fact(column, "Antal kvitton", summary.ReceiptCount.ToString(Swedish));
            Fact(column, "Snittkvitto", MoneyOrDash(summary.AverageReceipt, summary.CurrencyCode));
            Fact(column, "Median", MoneyOrDash(summary.MedianReceipt, summary.CurrencyCode));
            Fact(column, "Största kvitto", MoneyOrDash(summary.LargestReceipt, summary.CurrencyCode));

            if (compare)
            {
                var previous = $"{Day(summary.PreviousFrom)} – {Day(summary.PreviousTo)}: "
                    + Money(summary.PreviousTotalSpent, summary.CurrencyCode);
                Fact(column, "Föregående period", previous);
                Fact(column, "Förändring", Change(summary.ChangePercentage));
            }

            if (summary.ReceiptsWithoutTotal > 0)
            {
                column.Item().PaddingTop(4).Text(
                        $"{summary.ReceiptsWithoutTotal} kvitton saknar totalsumma och räknas inte in i "
                        + "snitt, median eller största.")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
            }
        });

    private static void Categories(IContainer container, CategoryBreakdownView view) =>
        container.Column(column =>
        {
            Heading(column, "Utgifter per kategori");

            var slices = view.Categories
                .Where(slice => slice.TotalSpent > 0)
                .Take(MaxRows)
                .ToArray();

            if (slices.Length == 0)
            {
                Empty(column);
                return;
            }

            var largest = slices.Max(slice => slice.TotalSpent);

            foreach (var slice in slices)
            {
                column.Item().PaddingVertical(2).Row(row =>
                {
                    row.ConstantItem(120).Text(slice.NameSv ?? "Utan kategori")
                        .FontSize(9);

                    row.ConstantItem(MaxBarWidth + 6).AlignMiddle().Element(bar => Bar(
                        bar,
                        largest == 0 ? 0 : (float)(slice.TotalSpent / largest),
                        slice.ColorHex ?? NeutralBar));

                    row.RelativeItem().AlignRight().Text(text =>
                    {
                        text.Span(Money(slice.TotalSpent, view.CurrencyCode)).FontSize(9);

                        if (slice.SharePercentage is { } share)
                        {
                            text.Span($"  ·  {share.ToString("0.#", Swedish)} %")
                                .FontSize(8).FontColor(Colors.Grey.Darken1);
                        }
                    });
                });
            }

            column.Item().PaddingTop(6).Row(row =>
            {
                row.ConstantItem(120).Text("Totalt").FontSize(9).SemiBold();
                row.ConstantItem(MaxBarWidth + 6);
                row.RelativeItem().AlignRight()
                    .Text(Money(view.TotalSpent, view.CurrencyCode)).FontSize(9).SemiBold();
            });

            var uncategorised = view.Categories.Count(slice => slice.CategoryId is null && slice.TotalSpent > 0);
            if (uncategorised > 0)
            {
                column.Item().PaddingTop(4)
                    .Text("Kvitton utan kategori ingår i raden \"Utan kategori\".")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
            }
        });

    private static void Vat(IContainer container, VatInsightsView view) =>
        container.Column(column =>
        {
            Heading(column, "Moms");

            if (view.ReceiptsWithVat == 0)
            {
                Empty(column, "Inga kvitton med moms i perioden.");
                return;
            }

            if (view.Rates.Count > 0)
            {
                var largest = view.Rates.Max(rate => rate.Amount);

                foreach (var rate in view.Rates)
                {
                    column.Item().PaddingVertical(2).Row(row =>
                    {
                        row.ConstantItem(120).Text(RateLabel(rate.Rate)).FontSize(9);
                        row.ConstantItem(MaxBarWidth + 6).AlignMiddle().Element(bar => Bar(
                            bar,
                            largest == 0 ? 0 : (float)(rate.Amount / largest),
                            Colors.Teal.Medium));
                        row.RelativeItem().AlignRight()
                            .Text(Money(rate.Amount, view.CurrencyCode)).FontSize(9);
                    });
                }
            }

            column.Item().PaddingTop(6).Column(facts =>
            {
                Fact(facts, "Total moms", Money(view.TotalVat, view.CurrencyCode));
                Fact(facts, "Dricks", Money(view.TipTotal, view.CurrencyCode));
            });

            if (view.ReceiptsWithVatButNoBreakdown > 0)
            {
                column.Item().PaddingTop(4).Text(
                        $"{view.ReceiptsWithVatButNoBreakdown} kvitton har en momssumma utan uppdelning "
                        + $"per sats ({Money(view.UnbrokenTaxTotal, view.CurrencyCode)}), som inte ingår "
                        + "i staplarna ovan.")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
            }
        });

    private static void Merchants(IContainer container, MerchantBreakdownView view) =>
        container.Column(column =>
        {
            Heading(column, "Största butiker");

            var shops = view.Merchants.Take(MaxRows).ToArray();

            if (shops.Length == 0)
            {
                Empty(column);
                return;
            }

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(3);
                    columns.ConstantColumn(60);
                    columns.ConstantColumn(90);
                });

                table.Header(header =>
                {
                    header.Cell().Text("Butik").FontSize(9).SemiBold();
                    header.Cell().AlignRight().Text("Besök").FontSize(9).SemiBold();
                    header.Cell().AlignRight().Text("Summa").FontSize(9).SemiBold();
                });

                foreach (var shop in shops)
                {
                    table.Cell().PaddingVertical(2).Text(shop.Name ?? "Okänd butik").FontSize(9);
                    table.Cell().PaddingVertical(2).AlignRight()
                        .Text(shop.Visits.ToString(Swedish)).FontSize(9);
                    table.Cell().PaddingVertical(2).AlignRight()
                        .Text(Money(shop.TotalSpent, view.CurrencyCode)).FontSize(9);
                }
            });

            if (view.MerchantCount > shops.Length)
            {
                column.Item().PaddingTop(4)
                    .Text($"Visar {shops.Length} av {view.MerchantCount} butiker i perioden.")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
            }
        });

    private static void Footer(IContainer container) =>
        container.Row(row =>
        {
            row.RelativeItem().Text("Genererad av Kvitton")
                .FontSize(8).FontColor(Colors.Grey.Darken1);
            row.RelativeItem().AlignRight().Text(text =>
            {
                text.DefaultTextStyle(style => style.FontSize(8).FontColor(Colors.Grey.Darken1));
                text.Span("Sida ");
                text.CurrentPageNumber();
                text.Span(" av ");
                text.TotalPages();
            });
        });

    private static void Heading(ColumnDescriptor column, string title)
    {
        column.Item().Text(title).FontSize(13).Bold().FontColor(Colors.Grey.Darken4);
        column.Item().PaddingTop(2).PaddingBottom(6)
            .LineHorizontal(0.75f).LineColor(Colors.Grey.Lighten2);
    }

    private static void Fact(ColumnDescriptor column, string label, string value) =>
        column.Item().PaddingVertical(1).Row(row =>
        {
            row.ConstantItem(150).Text(label).FontSize(9).FontColor(Colors.Grey.Darken1);
            row.RelativeItem().Text(value).FontSize(9);
        });

    private static void Empty(ColumnDescriptor column, string message = "Inga kvitton i perioden.") =>
        column.Item().Text(message).FontSize(9).Italic().FontColor(Colors.Grey.Darken1);

    private static void Bar(IContainer container, float fraction, string colorHex)
    {
        var width = Math.Clamp(fraction, 0f, 1f) * MaxBarWidth;

        container.Height(11).Width(Math.Max(width, 1.5f)).Background(colorHex);
    }

    private static string RateLabel(decimal? rate) =>
        rate is { } value ? $"{value.ToString("0.#", Swedish)} %" : "Utan angiven sats";

    private static string Day(DateOnly date) =>
        date.ToDateTime(TimeOnly.MinValue).ToString("d MMMM yyyy", Swedish);

    private static string Money(decimal amount, string? currencyCode)
    {
        var number = amount.ToString("N2", Swedish);

        return currencyCode is null or "SEK"
            ? $"{number} kr"
            : $"{number} {currencyCode}";
    }

    private static string MoneyOrDash(decimal? amount, string? currencyCode) =>
        amount is { } value ? Money(value, currencyCode) : "—";

    private static string Change(decimal? changePercentage)
    {
        if (changePercentage is not { } percentage)
        {
            return "ingen jämförelse";
        }

        var sign = percentage > 0 ? "+" : percentage < 0 ? "−" : string.Empty;

        return $"{sign}{Math.Abs(percentage).ToString("0.#", Swedish)} %";
    }
}
