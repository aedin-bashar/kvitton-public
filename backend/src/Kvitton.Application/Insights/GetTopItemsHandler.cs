using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Insights;

internal sealed class GetTopItemsHandler : IRequestHandler<GetTopItems, Result<ItemBreakdownView>>
{
    private readonly IItemInsightsReadModel _items;
    private readonly IClock _clock;

    public GetTopItemsHandler(IItemInsightsReadModel items, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(clock);

        _items = items;
        _clock = clock;
    }

    public async Task<Result<ItemBreakdownView>> HandleAsync(
        GetTopItems request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var period = request.From is { } from && request.To is { } to
            ? new SpendingPeriod(from, to)

            : SpendingPeriod.MonthOf(DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime));

        var lines = await _items
            .ReadAsync(request.UserId, period.From, period.To, cancellationToken)
            .ConfigureAwait(false);

        var figures = Figures(lines);

        return new ItemBreakdownView(
            period.From,
            period.To,
            ItemLines.SingleCurrency(lines.Select(line => line.CurrencyCode)),
            figures.Count,
            lines.Count,
            lines.Count(line => line.TotalPrice is null),
            lines.Count(line => string.IsNullOrEmpty(line.NormalisedName)),
            lines.DistinctBy(line => line.ReceiptId).Count(),
            AverageItemsPerReceipt(lines),
            AverageItemPrice(lines),
            [.. Top(figures, request.Top).Select(Slice)]);
    }

    private static IReadOnlyList<ItemFigures> Figures(IReadOnlyList<ItemLineRow> lines) =>
    [
        .. lines
            .Where(line => !string.IsNullOrEmpty(line.NormalisedName))
            .GroupBy(line => line.NormalisedName!, StringComparer.Ordinal)
            .Select(group => new ItemFigures(
                group.Key,
                Label(group),
                group.Count(),
                group.Sum(line => line.TotalPrice ?? decimal.Zero),
                DailyPrices(group))),
    ];

    private static string Label(IEnumerable<ItemLineRow> purchases) => purchases
        .OrderByDescending(line => line.Date)
        .ThenBy(line => line.Description, StringComparer.Ordinal)
        .Select(line => line.Description)
        .First();

    private static IReadOnlyList<decimal> DailyPrices(IEnumerable<ItemLineRow> purchases) =>
    [
        .. purchases
            .Select(line => (line.Date, Price: ItemLines.UnitPriceOf(
                line.UnitPrice,
                line.Quantity,
                line.TotalPrice)))
            .Where(reading => reading.Price is not null)
            .GroupBy(reading => reading.Date)
            .OrderBy(day => day.Key)
            .Select(day => day.Min(reading => reading.Price!.Value)),
    ];

    private static IReadOnlyList<ItemFigures> Top(IReadOnlyList<ItemFigures> figures, int top) =>
    [
        .. figures
            .OrderByDescending(item => item.TimesBought)
            .ThenByDescending(item => item.TotalSpent)
            .ThenBy(item => item.NormalisedName, StringComparer.Ordinal)
            .Take(top)
            .Concat(figures
                .OrderByDescending(item => item.TotalSpent)
                .ThenByDescending(item => item.TimesBought)
                .ThenBy(item => item.NormalisedName, StringComparer.Ordinal)
                .Take(top))
            .DistinctBy(item => item.NormalisedName, StringComparer.Ordinal)
            .OrderByDescending(item => item.TimesBought)
            .ThenByDescending(item => item.TotalSpent)
            .ThenBy(item => item.NormalisedName, StringComparer.Ordinal),
    ];

    private static ItemSpendingSlice Slice(ItemFigures figures)
    {
        var first = figures.DailyPrices.Count == 0 ? (decimal?)null : figures.DailyPrices[0];
        var latest = figures.DailyPrices.Count == 0
            ? null
            : (decimal?)figures.DailyPrices[^1];

        return new ItemSpendingSlice(
            figures.NormalisedName,
            figures.Label,
            figures.TimesBought,
            figures.TotalSpent,
            first,
            latest,
            Change(figures.DailyPrices));
    }

    private static decimal? Change(IReadOnlyList<decimal> dailyPrices) =>
        dailyPrices.Count < 2 || dailyPrices[0] == decimal.Zero
            ? null
            : Math.Round(
                (dailyPrices[^1] - dailyPrices[0]) / dailyPrices[0] * 100m,
                1,
                MidpointRounding.ToEven);

    private static decimal? AverageItemsPerReceipt(IReadOnlyList<ItemLineRow> lines)
    {
        var receipts = lines.DistinctBy(line => line.ReceiptId).Count();

        return receipts == 0
            ? null
            : Math.Round((decimal)lines.Count / receipts, 2, MidpointRounding.ToEven);
    }

    private static decimal? AverageItemPrice(IReadOnlyList<ItemLineRow> lines)
    {
        var priced = lines.Where(line => line.TotalPrice is not null).ToArray();

        return priced.Length == 0
            ? null
            : Math.Round(
                priced.Sum(line => line.TotalPrice!.Value) / priced.Length,
                2,
                MidpointRounding.ToEven);
    }

    private sealed record ItemFigures(
        string NormalisedName,
        string Label,
        int TimesBought,
        decimal TotalSpent,
        IReadOnlyList<decimal> DailyPrices);
}
