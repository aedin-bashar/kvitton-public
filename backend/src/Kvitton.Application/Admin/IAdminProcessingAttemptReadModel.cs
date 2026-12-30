using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

public interface IAdminProcessingAttemptReadModel
{
    public Task<AdminProcessingAttemptPage> ListAsync(
        AdminProcessingAttemptCriteria criteria,
        CancellationToken cancellationToken = default);
}

public sealed record AdminProcessingAttemptCriteria(
    ProcessingAttemptOutcome? Outcome,
    Guid? ReceiptId,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    ReceiptListOrder Order,
    int Skip,
    int Take);

public sealed record AdminProcessingAttemptPage(
    IReadOnlyList<AdminProcessingAttemptRow> Rows,
    int TotalCount,
    IReadOnlyList<AdminProcessingAttemptOutcomeCount> WindowOutcomeCounts);

public sealed record AdminProcessingAttemptRow(
    ReceiptId ReceiptId,
    int AttemptNumber,
    ProcessingAttemptOutcome Outcome,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? FinishedAtUtc,
    int? DurationMs,
    string? ProviderOperationId,
    string? ErrorCode,
    Guid? QuotaReservationId);

public sealed record AdminProcessingAttemptOutcomeCount(ProcessingAttemptOutcome Outcome, int Count);
