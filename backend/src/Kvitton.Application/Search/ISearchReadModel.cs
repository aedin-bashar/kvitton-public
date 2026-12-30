using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Search;

public interface ISearchReadModel
{
    public Task<IReadOnlyList<MerchantSearchRow>> SearchMerchantsAsync(
        Guid userId,
        string term,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<ItemSearchRow>> SearchItemsAsync(
        Guid userId,
        string term,
        int limit,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<ReceiptSearchRow>> SearchReceiptsByTotalAsync(
        Guid userId,
        decimal minInclusive,
        decimal maxExclusive,
        int limit,
        CancellationToken cancellationToken = default);
}

public sealed record MerchantSearchRow(
    MerchantId MerchantId,
    string Name,
    string? City,
    DateOnly? Date,
    decimal? Total,
    string? CurrencyCode);

public sealed record ItemSearchRow(
    ReceiptId ReceiptId,
    MerchantId? MerchantId,
    string Description,
    DateOnly? Date,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? TotalPrice,
    string? CurrencyCode);

public sealed record ReceiptSearchRow(
    ReceiptId ReceiptId,
    MerchantId? MerchantId,
    ReceiptStatus Status,
    DateOnly? Date,
    decimal Total,
    string? CurrencyCode);
