using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class UpdateAdminSettingsHandler
    : IRequestHandler<UpdateAdminSettings, Result<AdminSettings>>
{
    private readonly IAdminSettingsStore _store;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateAdminSettingsHandler(
        IAdminSettingsStore store,
        IAuditLog auditLog,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _store = store;
        _auditLog = auditLog;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<AdminSettings>> HandleAsync(
        UpdateAdminSettings request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = _clock.UtcNow;

        var settings = new AdminSettings(
            request.SignupOpen!.Value,
            request.DefaultUserMonthlyPages!.Value,
            request.MaintenanceBannerText?.Trim() ?? string.Empty);

        await _store
            .StageAsync(settings, request.AdminUserId, nowUtc, cancellationToken)
            .ConfigureAwait(false);

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.settings.updated",
            targetType: "AppSetting",
            targetId: "global",
            detail: Describe(settings),
            actorEmail: request.AdminEmail,
            occurredAtUtc: nowUtc,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return settings;
    }

    private static string Describe(AdminSettings settings) =>
        $"Signup {(settings.SignupOpen ? "open" : "closed")}; default cap "
        + $"{settings.DefaultUserMonthlyPages} pages/month; "
        + (string.IsNullOrEmpty(settings.MaintenanceBannerText)
            ? "no maintenance banner."
            : "maintenance banner set.");
}
