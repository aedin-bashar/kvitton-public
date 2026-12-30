using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;

namespace Kvitton.Application.Admin;

internal sealed class UnlockUserHandler : IRequestHandler<UnlockUser, Result>
{
    private readonly IIdentityService _identity;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public UnlockUserHandler(
        IIdentityService identity,
        IAuditLog auditLog,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _identity = identity;
        _auditLog = auditLog;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> HandleAsync(UnlockUser request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = _clock.UtcNow;

        var found = await _identity
            .SetLockoutAsync(request.TargetUserId, lockoutEndUtc: null, cancellationToken)
            .ConfigureAwait(false);

        if (!found)
        {
            return AdminErrors.UserNotFound;
        }

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.user.unlocked",
            targetType: "User",
            targetId: request.TargetUserId.ToString(),
            detail: "Cleared the lockout and reset the failed-attempt counter. "
                + "Sessions revoked by the lock are not restored.",
            actorEmail: request.AdminEmail,
            occurredAtUtc: nowUtc,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
