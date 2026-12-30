using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record ProcessReceipt(Guid UserId, ReceiptId Id)
    : IRequest<Result<ReceiptProcessingResult>>;

public enum ReceiptProcessingOutcome
{
    Extracted = 0,

    Waiting = 1,

    Failed = 2,

    NotProcessable = 3,

    Contended = 4,
}

public sealed record ReceiptProcessingResult
{
    private ReceiptProcessingResult(
        ReceiptProcessingOutcome outcome,
        ReceiptStatus status,
        ReceiptWaitingReason? waitingReason,
        ReceiptFailureReason? failureReason,
        int queuedReceiptsParked = 0)
    {
        Outcome = outcome;
        Status = status;
        WaitingReason = waitingReason;
        FailureReason = failureReason;
        QueuedReceiptsParked = queuedReceiptsParked;
    }

    public ReceiptProcessingOutcome Outcome { get; }

    public ReceiptStatus Status { get; }

    public ReceiptWaitingReason? WaitingReason { get; }

    public ReceiptFailureReason? FailureReason { get; }

    public int QueuedReceiptsParked { get; }

    public static ReceiptProcessingResult Extracted() =>
        new(
            ReceiptProcessingOutcome.Extracted,
            ReceiptStatus.NeedsReview,
            waitingReason: null,
            failureReason: null);

    public static ReceiptProcessingResult Waiting(
        ReceiptWaitingReason reason,
        int queuedReceiptsParked = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(queuedReceiptsParked);

        return new ReceiptProcessingResult(
            ReceiptProcessingOutcome.Waiting,
            ReceiptStatus.WaitingForQuota,
            reason,
            failureReason: null,
            queuedReceiptsParked);
    }

    public static ReceiptProcessingResult Failed(ReceiptFailureReason reason) =>
        new(
            ReceiptProcessingOutcome.Failed,
            ReceiptStatus.Failed,
            waitingReason: null,
            reason);

    public static ReceiptProcessingResult NotProcessable(ReceiptStatus status) =>
        new(
            ReceiptProcessingOutcome.NotProcessable,
            status,
            waitingReason: null,
            failureReason: null);

    public static ReceiptProcessingResult Contended() =>
        new(
            ReceiptProcessingOutcome.Contended,
            ReceiptStatus.Queued,
            waitingReason: null,
            failureReason: null);

    public override string ToString() => (WaitingReason, FailureReason) switch
    {
        (not null, _) => $"{Outcome}({WaitingReason})",
        (_, not null) => $"{Outcome}({FailureReason})",
        _ => $"{Outcome}({Status})",
    };
}
