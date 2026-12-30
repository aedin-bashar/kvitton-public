using System.Globalization;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;

namespace Kvitton.Application.Admin;

internal sealed class SetUserQuotaCapHandler : IRequestHandler<SetUserQuotaCap, Result<AdminUserQuota>>
{
    private readonly IAdminUserReadModel _users;
    private readonly IUserQuotaUsageStore _usageStore;
    private readonly IAuditLog _auditLog;
    private readonly IQuotaPeriodCalculator _calendar;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public SetUserQuotaCapHandler(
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
        SetUserQuotaCap request,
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

        usage.OverrideCap(request.CapPages, nowUtc);

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.user.quota_cap_changed",
            targetType: "User",
            targetId: request.TargetUserId.ToString(),
            detail: Describe(request.CapPages, periodKey),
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

    private static string Describe(int? capPages, string periodKey) => capPages is { } pages
        ? $"Set the monthly page cap to {pages.ToString(CultureInfo.InvariantCulture)} for {periodKey}."
        : $"Cleared the page cap override for {periodKey}, reverting to the default.";
}
