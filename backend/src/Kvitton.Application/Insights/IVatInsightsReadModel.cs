using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

public interface IVatInsightsReadModel
{
    public Task<IReadOnlyList<VatReceiptRow>> ReadReceiptsAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        bool businessOnly,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<VatRateLineRow>> ReadRateLinesAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        bool businessOnly,
        CancellationToken cancellationToken = default);
}

public sealed record VatReceiptRow(
    ReceiptId ReceiptId,
    DateOnly Date,
    decimal? TotalTax,
    decimal? Tip,
    string? CurrencyCode,
    bool IsBusinessExpense);

public sealed record VatRateLineRow(
    ReceiptId ReceiptId,
    decimal? Rate,
    decimal Amount);
