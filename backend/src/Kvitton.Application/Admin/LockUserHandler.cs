using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;

namespace Kvitton.Application.Admin;

internal sealed class LockUserHandler : IRequestHandler<LockUser, Result>
{
    private readonly IIdentityService _identity;
    private readonly IRefreshTokenService _sessions;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public LockUserHandler(
        IIdentityService identity,
        IRefreshTokenService sessions,
        IAuditLog auditLog,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _identity = identity;
        _sessions = sessions;
        _auditLog = auditLog;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> HandleAsync(LockUser request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.TargetUserId == request.AdminUserId)
        {
            return AdminErrors.CannotTargetSelf;
        }

        var nowUtc = _clock.UtcNow;

        var found = await _identity
            .SetLockoutAsync(request.TargetUserId, DateTimeOffset.MaxValue, cancellationToken)
            .ConfigureAwait(false);

        if (!found)
        {
            return AdminErrors.UserNotFound;
        }

        var revoked = await _sessions
            .RevokeAllSessionsAsync(request.TargetUserId, cancellationToken)
            .ConfigureAwait(false);

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.user.locked",
            targetType: "User",
            targetId: request.TargetUserId.ToString(),
            detail: $"Locked the account and revoked {revoked} active session(s).",
            actorEmail: request.AdminEmail,
            occurredAtUtc: nowUtc,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
