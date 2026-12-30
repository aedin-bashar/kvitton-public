using System.Globalization;
using System.Text;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Export;

internal static class ReceiptCsvWriter
{
    private static readonly string[] Header =
    [
        "Kvitto-ID",
        "Inköpsdatum",
        "Butik",
        "Kategori",
        "Valuta",
        "Delsumma",
        "Moms",
        "Dricks",
        "Totalt",
        "Företagsutlägg",
        "Radnr",
        "Artikel",
        "Antal",
        "Styckpris",
        "Radsumma",
        "Moms%",
    ];

    public static string Write(
        IReadOnlyList<ReceiptExportRow> rows,
        IReadOnlyDictionary<CategoryId, string> categoryNames)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(categoryNames);

        var builder = new StringBuilder();

        Csv.AppendRow(builder, Header);

        foreach (var receipt in rows)
        {
            var category = receipt.CategoryId is { } id && categoryNames.TryGetValue(id, out var name)
                ? name
                : null;

            string?[] receiptCells =
            [
                receipt.ReceiptId.Value.ToString(),
                Csv.Date(receipt.TransactionDate),
                Csv.Text(receipt.MerchantName),
                Csv.Text(category),
                Csv.Text(receipt.CurrencyCode),
                Csv.Number(receipt.Subtotal),
                Csv.Number(receipt.Tax),
                Csv.Number(receipt.Tip),
                Csv.Number(receipt.Total),
                receipt.IsBusinessExpense ? "Ja" : "Nej",
            ];

            if (receipt.Items.Count == 0)
            {
                Csv.AppendRow(builder, [.. receiptCells, null, null, null, null, null, null]);

                continue;
            }

            foreach (var item in receipt.Items)
            {
                Csv.AppendRow(builder,
                [
                    .. receiptCells,
                    item.SortOrder.ToString(CultureInfo.InvariantCulture),
                    Csv.Text(item.Description),
                    Csv.Number(item.Quantity),
                    Csv.Number(item.UnitPrice),
                    Csv.Number(item.TotalPrice),
                    Csv.Number(item.VatRate),
                ]);
            }
        }

        return builder.ToString();
    }
}
