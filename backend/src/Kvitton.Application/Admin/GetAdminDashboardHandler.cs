using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

internal sealed class GetAdminDashboardHandler
    : IRequestHandler<GetAdminDashboard, Result<AdminDashboardView>>
{
    private const int WindowDays = 30;

    private readonly IAdminDashboardReadModel _readModel;
    private readonly IWorkerHeartbeatRegistry _heartbeats;
    private readonly IQuotaPeriodCalculator _calendar;
    private readonly IClock _clock;

    public GetAdminDashboardHandler(
        IAdminDashboardReadModel readModel,
        IWorkerHeartbeatRegistry heartbeats,
        IQuotaPeriodCalculator calendar,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(readModel);
        ArgumentNullException.ThrowIfNull(heartbeats);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(clock);

        _readModel = readModel;
        _heartbeats = heartbeats;
        _calendar = calendar;
        _clock = clock;
    }

    public async Task<Result<AdminDashboardView>> HandleAsync(
        GetAdminDashboard request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = _clock.UtcNow;
        var today = DateOnly.FromDateTime(nowUtc.UtcDateTime);
        var windowStart = today.AddDays(-(WindowDays - 1));
        var windowStartUtc = new DateTimeOffset(windowStart, TimeOnly.MinValue, TimeSpan.Zero);
        var periodKey = _calendar.PeriodKeyAt(nowUtc);

        var data = await _readModel
            .ReadAsync(new AdminDashboardCriteria(periodKey, nowUtc, windowStartUtc), cancellationToken)
            .ConfigureAwait(false);

        return new AdminDashboardView(
            nowUtc,
            _heartbeats.StartedAtUtc,
            nowUtc - _heartbeats.StartedAtUtc,
            BuildUsers(data.Users),
            BuildReceipts(data.ReceiptsByStatus),
            BuildQuota(periodKey, data.Quota),
            BuildProcessing(data.RecentAttempts),
            new AdminDashboardDataQuality(
                data.DataQuality.ConfirmedReceipts,
                data.DataQuality.InconsistentTotals,
                data.DataQuality.CorrectedReceipts),
            AdminWorkerHeartbeatSnapshot.Build(_heartbeats, nowUtc),
            BuildDailySeries(windowStart, today, data.RecentAttempts));
    }

    private static AdminDashboardUsers BuildUsers(AdminUserCounts users) => new(
        users.Total,
        users.Verified,
        Math.Max(0, users.Total - users.Verified),
        users.LockedOut,
        users.Admins);

    private static AdminDashboardReceipts BuildReceipts(IReadOnlyList<AdminReceiptStatusCount> counts)
    {
        var byStatus = counts.ToDictionary(row => row.Status, row => row.Count);

        var tallies = Enum.GetValues<ReceiptStatus>()
            .Select(status => new AdminReceiptStatusTally(
                CamelCase(status.ToString()),
                byStatus.GetValueOrDefault(status)))
            .ToArray();

        return new AdminDashboardReceipts(tallies.Sum(tally => tally.Count), tallies);
    }

    private AdminDashboardQuota BuildQuota(string periodKey, AdminQuotaGauge quota)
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

    private static AdminDashboardProcessing BuildProcessing(
        IReadOnlyList<AdminProcessingAttemptRecord> attempts)
    {
        var succeeded = attempts.Count(a => a.Outcome == ProcessingAttemptOutcome.Succeeded);
        var failed = attempts.Count(a => IsTechnicalFailure(a.Outcome));
        var terminal = succeeded + failed;

        var rate = terminal is 0
            ? (decimal?)null
            : Math.Round(failed / (decimal)terminal * 100m, 1);

        return new AdminDashboardProcessing(WindowDays, attempts.Count, succeeded, failed, rate);
    }

    private static IReadOnlyList<AdminDashboardDay> BuildDailySeries(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<AdminProcessingAttemptRecord> attempts)
    {
        var processed = new Dictionary<DateOnly, int>();
        var failed = new Dictionary<DateOnly, int>();

        foreach (var attempt in attempts)
        {
            var day = DateOnly.FromDateTime(attempt.StartedAtUtc.UtcDateTime);

            if (day < from || day > to)
            {
                continue;
            }

            if (attempt.Outcome == ProcessingAttemptOutcome.Succeeded)
            {
                processed[day] = processed.GetValueOrDefault(day) + 1;
            }
            else if (IsTechnicalFailure(attempt.Outcome))
            {
                failed[day] = failed.GetValueOrDefault(day) + 1;
            }
        }

        var days = new List<AdminDashboardDay>();

        for (var day = from; day <= to; day = day.AddDays(1))
        {
            days.Add(new AdminDashboardDay(
                day,
                processed.GetValueOrDefault(day),
                failed.GetValueOrDefault(day)));
        }

        return days;
    }

    private static bool IsTechnicalFailure(ProcessingAttemptOutcome outcome) => outcome is
        ProcessingAttemptOutcome.Throttled
        or ProcessingAttemptOutcome.Unreadable
        or ProcessingAttemptOutcome.ProviderError
        or ProcessingAttemptOutcome.InternalError;

    private static string CamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
