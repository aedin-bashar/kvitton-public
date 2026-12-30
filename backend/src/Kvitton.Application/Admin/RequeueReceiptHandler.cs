using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

internal sealed class RequeueReceiptHandler : IRequestHandler<RequeueReceipt, Result>
{
    private readonly IAdminReceiptStore _receipts;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public RequeueReceiptHandler(
        IAdminReceiptStore receipts,
        IAuditLog auditLog,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _receipts = receipts;
        _auditLog = auditLog;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> HandleAsync(RequeueReceipt request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var receipt = await _receipts
            .FindAsync(request.ReceiptId, cancellationToken)
            .ConfigureAwait(false);

        if (receipt is null)
        {
            return AdminErrors.ReceiptNotFound;
        }

        var nowUtc = _clock.UtcNow;
        var from = receipt.Status;

        switch (from)
        {
            case ReceiptStatus.Failed:
                receipt.Retry(nowUtc);
                break;

            case ReceiptStatus.WaitingForQuota:
                receipt.Requeue(nowUtc);
                break;

            default:
                return ReceiptErrors.InvalidState;
        }

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.receipt.requeued",
            targetType: "Receipt",
            targetId: request.ReceiptId.ToString(),
            detail: $"Sent the receipt back to the queue for another attempt (was {from}).",
            actorEmail: request.AdminEmail,
            occurredAtUtc: nowUtc,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
