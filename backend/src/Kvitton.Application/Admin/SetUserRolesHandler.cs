using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;

namespace Kvitton.Application.Admin;

internal sealed class SetUserRolesHandler : IRequestHandler<SetUserRoles, Result>
{
    private readonly IIdentityService _identity;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public SetUserRolesHandler(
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

    public async Task<Result> HandleAsync(SetUserRoles request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.TargetUserId == request.AdminUserId)
        {
            return AdminErrors.CannotTargetSelf;
        }

        var nowUtc = _clock.UtcNow;

        var result = await _identity
            .SetRolesAsync(request.TargetUserId, request.Roles, cancellationToken)
            .ConfigureAwait(false);

        switch (result.Outcome)
        {
            case RoleChangeOutcome.Succeeded:
                break;

            case RoleChangeOutcome.UserNotFound:
                return AdminErrors.UserNotFound;

            default:
                throw new InvalidOperationException(
                    $"Setting roles for {request.TargetUserId} failed ({result.Outcome}): "
                    + string.Join("; ", result.Errors));
        }

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.user.roles_changed",
            targetType: "User",
            targetId: request.TargetUserId.ToString(),
            detail: request.Roles.Count == 0
                ? "Removed every role from the account."
                : $"Set the account's roles to [{string.Join(", ", request.Roles)}].",
            actorEmail: request.AdminEmail,
            occurredAtUtc: nowUtc,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
