using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

public sealed record GetItemPriceHistory(Guid UserId, string NormalisedName, MerchantId? MerchantId, DateOnly? From = null, DateOnly? To = null)
    : IRequest<Result<ItemPriceHistoryView>>;

public sealed record ItemPriceHistoryView(
    string NormalisedName,
    string? Label,
    string? CurrencyCode,
    int TimesBought,
    decimal TotalSpent,
    int PurchasesWithoutUnitPrice,
    int PurchasesWithoutMerchant,
    DateOnly? FirstPurchase,
    DateOnly? LatestPurchase,
    decimal? FirstUnitPrice,
    decimal? LatestUnitPrice,
    decimal? LowestUnitPrice,
    decimal? HighestUnitPrice,
    decimal? PriceChangePercent,
    IReadOnlyList<ItemPriceSeries> Merchants);

public sealed record ItemPriceSeries(
    MerchantId MerchantId,
    string? Name,
    int TimesBought,
    decimal TotalSpent,
    decimal? FirstUnitPrice,
    decimal? LatestUnitPrice,
    decimal? LowestUnitPrice,
    decimal? PriceChangePercent,
    IReadOnlyList<ItemPricePoint> Points);

public sealed record ItemPricePoint(DateOnly Date, decimal UnitPrice);
