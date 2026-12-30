using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record RecoverStuckReceipts(TimeSpan Timeout)
    : IRequest<Result<RecoveredStuckReceipts>>
{
    public TimeSpan Timeout { get; } = Timeout > TimeSpan.Zero
        ? Timeout
        : throw new ArgumentOutOfRangeException(
            nameof(Timeout),
            Timeout,
            "A receipt counts as abandoned after some time has passed, so the timeout is positive.");
}

public sealed record RecoveredStuckReceipts(int Requeued, int Failed)
{
    public int Count => Requeued + Failed;
}
