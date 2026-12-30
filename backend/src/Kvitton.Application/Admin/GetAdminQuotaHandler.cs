using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;

namespace Kvitton.Application.Admin;

internal sealed class GetAdminQuotaHandler : IRequestHandler<GetAdminQuota, Result<AdminQuotaView>>
{
    private readonly IAdminQuotaReadModel _readModel;
    private readonly IQuotaPeriodCalculator _calendar;
    private readonly IClock _clock;

    public GetAdminQuotaHandler(
        IAdminQuotaReadModel readModel,
        IQuotaPeriodCalculator calendar,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(readModel);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(clock);

        _readModel = readModel;
        _calendar = calendar;
        _clock = clock;
    }

    public async Task<Result<AdminQuotaView>> HandleAsync(
        GetAdminQuota request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = _clock.UtcNow;
        var periodKey = _calendar.PeriodKeyAt(nowUtc);

        var data = await _readModel
            .ReadAsync(new AdminQuotaReadCriteria(periodKey, nowUtc), cancellationToken)
            .ConfigureAwait(false);

        return new AdminQuotaView(BuildGlobal(periodKey, data.Global), data.Users, data.WaitingQueue);
    }

    private static AdminDashboardQuota BuildGlobal(string periodKey, AdminQuotaGauge quota)
    {
        var remaining = quota.ProviderReportedExhausted
            ? 0
            : Math.Max(0, quota.LimitPages - quota.CompletedPages - quota.ReservedPages);

        return new AdminDashboardQuota(
            periodKey,
            quota.LimitPages,
            quota.CompletedPages,
            quota.ReservedPages,
            remaining,
            quota.ProviderReportedExhausted,
            quota.UsersWithUsage,
            quota.UsersAtCap);
    }
}
