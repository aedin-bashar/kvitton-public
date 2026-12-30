using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

public sealed record GetTopItems(Guid UserId, DateOnly? From, DateOnly? To, int Top)
    : IRequest<Result<ItemBreakdownView>>
{
    public const int DefaultTop = 20;

    public const int MaximumTop = 100;
}

public sealed record ItemBreakdownView(
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    int ItemCount,
    int LinesCounted,
    int LinesWithoutTotal,
    int LinesWithoutKey,
    int ReceiptsWithItems,
    decimal? AverageItemsPerReceipt,
    decimal? AverageItemPrice,
    IReadOnlyList<ItemSpendingSlice> Items);

public sealed record ItemSpendingSlice(
    string NormalisedName,
    string Label,
    int TimesBought,
    decimal TotalSpent,
    decimal? FirstUnitPrice,
    decimal? LatestUnitPrice,
    decimal? PriceChangePercent);
