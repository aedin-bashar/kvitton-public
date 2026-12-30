using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Search;

public sealed record SearchReceipts(Guid UserId, string Query)
    : IRequest<Result<SearchResults>>
{
    public const int MinQueryLength = 2;

    public const int MaxQueryLength = 100;

    public const int MaxResultsPerGroup = 25;
}

public sealed record SearchResults(
    string Query,
    IReadOnlyList<MerchantSearchHit> Merchants,
    bool MoreMerchants,
    IReadOnlyList<ItemSearchHit> Items,
    bool MoreItems,
    IReadOnlyList<ReceiptSearchHit> Receipts,
    bool MoreReceipts);

public sealed record MerchantSearchHit(
    Guid MerchantId,
    string Name,
    string? City,
    int Visits,
    decimal TotalSpent,
    string? CurrencyCode,
    DateOnly? LastVisit);

public sealed record ItemSearchHit(
    Guid ReceiptId,
    string Description,
    string? MerchantName,
    DateOnly? Date,
    decimal? UnitPrice,
    decimal? TotalPrice,
    string? CurrencyCode);

public sealed record ReceiptSearchHit(
    Guid ReceiptId,
    string? MerchantName,
    ReceiptStatus Status,
    DateOnly? Date,
    decimal Total,
    string? CurrencyCode);
