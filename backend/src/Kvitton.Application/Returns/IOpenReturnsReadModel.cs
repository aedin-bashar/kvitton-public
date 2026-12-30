using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Returns;

public interface IOpenReturnsReadModel
{
    public Task<IReadOnlyList<OpenReturnRow>> ReadOpenAsync(
        Guid userId,
        DateOnly asOf,
        CancellationToken cancellationToken = default);
}

public sealed record OpenReturnRow(
    ReceiptId ReceiptId,
    string? MerchantName,
    DateOnly PurchaseDate,
    decimal? TotalAmount,
    string? CurrencyCode,
    DateOnly ReturnDeadline);
