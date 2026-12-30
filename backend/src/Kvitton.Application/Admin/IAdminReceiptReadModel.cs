using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

public interface IAdminReceiptReadModel
{
    public Task<AdminReceiptPage> ListAsync(
        AdminReceiptListCriteria criteria,
        CancellationToken cancellationToken = default);
}

public sealed record AdminReceiptListCriteria(
    ReceiptStatus? Status,
    Guid? UserId,
    ReceiptListOrder Order,
    int Skip,
    int Take);

public sealed record AdminReceiptPage(IReadOnlyList<AdminReceiptRow> Rows, int TotalCount);

public sealed record AdminReceiptRow(
    ReceiptId ReceiptId,
    Guid UserId,
    string Email,
    ReceiptStatus Status,
    ReceiptWaitingReason? WaitingReason,
    ReceiptFailureReason? FailureReason,
    DateTimeOffset? NextAutomaticRetryAtUtc,
    DateTimeOffset? LastProcessingAttemptAtUtc,
    int ProcessingAttemptCount,
    string? MerchantName,
    decimal? TotalAmount,
    string? CurrencyCode,
    DateOnly? TransactionDate,
    DateTimeOffset UploadedAtUtc,
    DateTimeOffset UpdatedAtUtc);
