using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

internal sealed class GetItemPriceHistoryHandler
    : IRequestHandler<GetItemPriceHistory, Result<ItemPriceHistoryView>>
{
    private readonly IItemInsightsReadModel _items;
    private readonly IMerchantRepository _merchants;

    public GetItemPriceHistoryHandler(IItemInsightsReadModel items, IMerchantRepository merchants)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(merchants);

        _items = items;
        _merchants = merchants;
    }

    public async Task<Result<ItemPriceHistoryView>> HandleAsync(
        GetItemPriceHistory request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var key = NormalisedItemName.TryFrom(request.NormalisedName, out var normalised)
            ? normalised.Value
            : string.Empty;

        var purchases = key.Length == 0
            ? []
            : await _items
                .ReadPriceHistoryAsync(request.UserId, key, request.MerchantId, cancellationToken, request.From, request.To)
                .ConfigureAwait(false);

        var overall = DailyPrices(purchases);
        var shops = Series(purchases);

        var names = await ResolveNamesAsync(
                [.. shops.Select(shop => shop.MerchantId)],
                cancellationToken)
            .ConfigureAwait(false);

        return new ItemPriceHistoryView(
            key,
            purchases.Count == 0 ? null : Label(purchases),
            ItemLines.SingleCurrency(purchases.Select(purchase => purchase.CurrencyCode)),
            purchases.Count,
            purchases.Sum(purchase => purchase.TotalPrice ?? decimal.Zero),
            purchases.Count(purchase => UnitPrice(purchase) is null),
            purchases.Count(purchase => purchase.MerchantId is null),
            purchases.Count == 0 ? null : purchases.Min(purchase => purchase.Date),
            purchases.Count == 0 ? null : purchases.Max(purchase => purchase.Date),
            First(overall),
            Latest(overall),
            overall.Count == 0 ? null : overall.Min(),
            overall.Count == 0 ? null : overall.Max(),
            Change(overall),
            [
                .. shops
                    .Select(shop => new ItemPriceSeries(
                        shop.MerchantId,
                        names.GetValueOrDefault(shop.MerchantId),
                        shop.TimesBought,
                        shop.TotalSpent,
                        First(shop.DailyPrices),
                        Latest(shop.DailyPrices),
                        shop.DailyPrices.Count == 0 ? null : shop.DailyPrices.Min(),
                        Change(shop.DailyPrices),
                        [.. shop.Points]))

                    .OrderBy(series => series.LatestUnitPrice is null)
                    .ThenBy(series => series.LatestUnitPrice ?? decimal.Zero)
                    .ThenBy(series => series.MerchantId.Value),
            ]);
    }

    private static string Label(IEnumerable<ItemPriceRow> purchases) => purchases
        .OrderByDescending(purchase => purchase.Date)
        .ThenBy(purchase => purchase.Description, StringComparer.Ordinal)
        .Select(purchase => purchase.Description)
        .First();

    private static decimal? UnitPrice(ItemPriceRow purchase) =>
        ItemLines.UnitPriceOf(purchase.UnitPrice, purchase.Quantity, purchase.TotalPrice);

    private static IReadOnlyList<decimal> DailyPrices(IEnumerable<ItemPriceRow> purchases) =>
        [.. Points(purchases).Select(point => point.UnitPrice)];

    private static IReadOnlyList<ItemPricePoint> Points(IEnumerable<ItemPriceRow> purchases) =>
    [
        .. purchases
            .Select(purchase => (purchase.Date, Price: UnitPrice(purchase)))
            .Where(reading => reading.Price is not null)
            .GroupBy(reading => reading.Date)
            .OrderBy(day => day.Key)
            .Select(day => new ItemPricePoint(day.Key, day.Min(reading => reading.Price!.Value))),
    ];

    private static decimal? First(IReadOnlyList<decimal> dailyPrices) =>
        dailyPrices.Count == 0 ? null : dailyPrices[0];

    private static decimal? Latest(IReadOnlyList<decimal> dailyPrices) =>
        dailyPrices.Count == 0 ? null : dailyPrices[^1];

    private static decimal? Change(IReadOnlyList<decimal> dailyPrices) =>
        dailyPrices.Count < 2 || dailyPrices[0] == decimal.Zero
            ? null
            : Math.Round(
                (dailyPrices[^1] - dailyPrices[0]) / dailyPrices[0] * 100m,
                1,
                MidpointRounding.ToEven);

    private static IReadOnlyList<ShopFigures> Series(IReadOnlyList<ItemPriceRow> purchases) =>
    [
        .. purchases
            .Where(purchase => purchase.MerchantId is not null)
            .GroupBy(purchase => purchase.MerchantId!.Value)
            .Select(group => new ShopFigures(
                group.Key,
                group.Count(),
                group.Sum(purchase => purchase.TotalPrice ?? decimal.Zero),
                Points(group),
                DailyPrices(group))),
    ];

    private async Task<IReadOnlyDictionary<MerchantId, string>> ResolveNamesAsync(
        IReadOnlyList<MerchantId> ids,
        CancellationToken cancellationToken)
    {
        var merchants = await _merchants
            .ListByIdsAsync([.. ids.Distinct()], cancellationToken)
            .ConfigureAwait(false);

        return merchants.ToDictionary(merchant => merchant.Id, merchant => merchant.CanonicalName);
    }

    private sealed record ShopFigures(
        MerchantId MerchantId,
        int TimesBought,
        decimal TotalSpent,
        IReadOnlyList<ItemPricePoint> Points,
        IReadOnlyList<decimal> DailyPrices);
}
