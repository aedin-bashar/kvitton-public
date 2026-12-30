using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

internal sealed class RequeueWaitingReceiptsHandler
    : IRequestHandler<RequeueWaitingReceipts, Result<RequeuedWaitingReceipts>>
{
    internal const int BatchSize = 100;

    private static readonly ReceiptWaitingReason[] ResolvableBeforeTheDate =
    [
        ReceiptWaitingReason.UserMonthlyCapReached,
        ReceiptWaitingReason.ProviderUnavailable,
    ];

    private readonly IReceiptRepository _receipts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public RequeueWaitingReceiptsHandler(
        IReceiptRepository receipts,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<Result<RequeuedWaitingReceipts>> HandleAsync(
        RequeueWaitingReceipts request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = _clock.UtcNow;

        var due = await _receipts
            .FindRequeueableAsync(ResolvableBeforeTheDate, now, BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (due.Count is 0)
        {
            return new RequeuedWaitingReceipts(0);
        }

        foreach (var receipt in due)
        {
            receipt.Requeue(now);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new RequeuedWaitingReceipts(due.Count);
    }
}
