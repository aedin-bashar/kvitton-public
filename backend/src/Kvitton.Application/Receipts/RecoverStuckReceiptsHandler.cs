using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

internal sealed class RecoverStuckReceiptsHandler
    : IRequestHandler<RecoverStuckReceipts, Result<RecoveredStuckReceipts>>
{
    internal const int BatchSize = 20;

    private readonly IReceiptRepository _receipts;
    private readonly IQuotaReservationService _quota;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public RecoverStuckReceiptsHandler(
        IReceiptRepository receipts,
        IQuotaReservationService quota,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(quota);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _quota = quota;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<Result<RecoveredStuckReceipts>> HandleAsync(
        RecoverStuckReceipts request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = _clock.UtcNow;

        var stuck = await _receipts
            .FindStuckProcessingAsync(now - request.Timeout, BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (stuck.Count is 0)
        {
            return new RecoveredStuckReceipts(0, 0);
        }

        var verdicts = new List<(Receipt Receipt, bool ProvablyNotSent)>(stuck.Count);

        foreach (var receipt in stuck)
        {
            verdicts.Add((receipt, await JudgeAsync(receipt, now, cancellationToken).ConfigureAwait(false)));
        }

        var requeued = 0;
        var failed = 0;

        foreach (var (receipt, provablyNotSent) in verdicts)
        {
            if (provablyNotSent)
            {
                receipt.RecoverToQueue(now);

                requeued++;

                continue;
            }

            receipt.Fail(ReceiptFailureReason.InternalError, now);

            failed++;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new RecoveredStuckReceipts(requeued, failed);
    }

    private async Task<bool> JudgeAsync(
        Receipt receipt,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        var reservation = await _quota
            .FindLatestForReceiptAsync(receipt.Id, cancellationToken)
            .ConfigureAwait(false);

        if (reservation is null)
        {
            return false;
        }

        if (reservation.IsOutstanding)
        {
            await _quota
                .SettleAsync(reservation.Id, QuotaSettlement.Uncertain, nowUtc, cancellationToken)
                .ConfigureAwait(false);

            return false;
        }

        return reservation.Status is QuotaReservationStatus.Released;
    }
}
