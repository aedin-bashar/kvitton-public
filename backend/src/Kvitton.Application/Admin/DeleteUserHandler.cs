using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Privacy;

namespace Kvitton.Application.Admin;

internal sealed class DeleteUserHandler : IRequestHandler<DeleteUser, Result>
{
    private readonly IAccountEraser _eraser;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public DeleteUserHandler(
        IAccountEraser eraser,
        IAuditLog auditLog,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(eraser);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _eraser = eraser;
        _auditLog = auditLog;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> HandleAsync(DeleteUser request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.TargetUserId == request.AdminUserId)
        {
            return AdminErrors.CannotTargetSelf;
        }

        var nowUtc = _clock.UtcNow;

        var outcome = await _eraser
            .EraseAsync(request.TargetUserId, cancellationToken)
            .ConfigureAwait(false);

        if (outcome is null)
        {
            return AdminErrors.UserNotFound;
        }

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.user.deleted",
            targetType: "User",
            targetId: request.TargetUserId.ToString(),
            detail: $"Erased the account for {outcome.Email}: "
                + $"{outcome.ReceiptsErased} receipt(s), {outcome.ImagesErased} image(s).",
            actorEmail: request.AdminEmail,
            occurredAtUtc: nowUtc,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
