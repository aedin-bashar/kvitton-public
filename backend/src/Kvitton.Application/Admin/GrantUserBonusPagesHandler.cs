using System.Globalization;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;

namespace Kvitton.Application.Admin;

internal sealed class GrantUserBonusPagesHandler : IRequestHandler<GrantUserBonusPages, Result<AdminUserQuota>>
{
    private readonly IAdminUserReadModel _users;
    private readonly IUserQuotaUsageStore _usageStore;
    private readonly IAuditLog _auditLog;
    private readonly IQuotaPeriodCalculator _calendar;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public GrantUserBonusPagesHandler(
        IAdminUserReadModel users,
        IUserQuotaUsageStore usageStore,
        IAuditLog auditLog,
        IQuotaPeriodCalculator calendar,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(usageStore);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _users = users;
        _usageStore = usageStore;
        _auditLog = auditLog;
        _calendar = calendar;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<AdminUserQuota>> HandleAsync(
        GrantUserBonusPages request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = _clock.UtcNow;
        var periodKey = _calendar.PeriodKeyAt(nowUtc);

        var before = await _users
            .FindQuotaAsync(request.TargetUserId, periodKey, cancellationToken)
            .ConfigureAwait(false);

        if (before is null)
        {
            return AdminErrors.UserNotFound;
        }

        var usage = await _usageStore
            .FindOrOpenAsync(request.TargetUserId, periodKey, nowUtc, cancellationToken)
            .ConfigureAwait(false);

        usage.GrantBonusPages(request.Pages, nowUtc);

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.user.bonus_pages_granted",
            targetType: "User",
            targetId: request.TargetUserId.ToString(),
            detail: $"Granted {request.Pages.ToString(CultureInfo.InvariantCulture)} bonus page(s) for {periodKey}.",
            actorEmail: request.AdminEmail,
            occurredAtUtc: nowUtc,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var after = await _users
            .FindQuotaAsync(request.TargetUserId, periodKey, cancellationToken)
            .ConfigureAwait(false);

        return after!;
    }
}
