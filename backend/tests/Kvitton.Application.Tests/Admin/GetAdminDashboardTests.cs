using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Receipts;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class GetAdminDashboardTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task It_reads_the_current_month_and_a_thirty_day_window()
    {
        var world = new World();

        _ = await world.GetAsync();

        var criteria = Assert.IsType<AdminDashboardCriteria>(world.ReadModel.LastRead);

        Assert.Equal("2026-09", criteria.PeriodKey);
        Assert.Equal(Now, criteria.NowUtc);

        Assert.Equal(
            new DateTimeOffset(2026, 8, 19, 0, 0, 0, TimeSpan.Zero),
            criteria.ProcessingWindowStartUtc);
    }

    [Fact]
    public async Task Every_status_is_a_bar_even_when_no_receipt_is_in_it()
    {
        var world = new World();

        world.ReadModel.Data = world.ReadModel.Data with
        {
            ReceiptsByStatus =
            [
                new AdminReceiptStatusCount(ReceiptStatus.Confirmed, 40),
                new AdminReceiptStatusCount(ReceiptStatus.NeedsReview, 3),
            ],
        };

        var view = (await world.GetAsync()).Value;

        Assert.Equal(7, view.Receipts.ByStatus.Count);
        Assert.Equal(43, view.Receipts.Total);

        var confirmed = Assert.Single(view.Receipts.ByStatus, tally => tally.Status == "confirmed");
        Assert.Equal(40, confirmed.Count);

        var waiting = Assert.Single(view.Receipts.ByStatus, tally => tally.Status == "waitingForQuota");
        Assert.Equal(0, waiting.Count);
    }

    [Fact]
    public async Task The_failure_rate_counts_technical_failures_and_not_quota_exhaustion()
    {
        var world = new World();

        world.ReadModel.Data = world.ReadModel.Data with
        {
            RecentAttempts =
            [
                Attempt(ProcessingAttemptOutcome.Succeeded, daysAgo: 1),
                Attempt(ProcessingAttemptOutcome.Succeeded, daysAgo: 1),
                Attempt(ProcessingAttemptOutcome.Succeeded, daysAgo: 2),
                Attempt(ProcessingAttemptOutcome.ProviderError, daysAgo: 2),
                Attempt(ProcessingAttemptOutcome.QuotaExhausted, daysAgo: 3),
            ],
        };

        var view = (await world.GetAsync()).Value;

        Assert.Equal(30, view.Processing.WindowDays);
        Assert.Equal(5, view.Processing.Attempts);
        Assert.Equal(3, view.Processing.Succeeded);
        Assert.Equal(1, view.Processing.Failed);

        Assert.Equal(25.0m, view.Processing.FailureRatePercent);
    }

    [Fact]
    public async Task The_failure_rate_is_null_when_nothing_reached_a_read_outcome()
    {
        var world = new World();

        var view = (await world.GetAsync()).Value;

        Assert.Null(view.Processing.FailureRatePercent);
    }

    [Fact]
    public async Task The_daily_series_is_thirty_points_with_the_attempts_dropped_on_their_day()
    {
        var world = new World();

        world.ReadModel.Data = world.ReadModel.Data with
        {
            RecentAttempts =
            [
                Attempt(ProcessingAttemptOutcome.Succeeded, daysAgo: 0),
                Attempt(ProcessingAttemptOutcome.Succeeded, daysAgo: 0),
                Attempt(ProcessingAttemptOutcome.Unreadable, daysAgo: 0),
                Attempt(ProcessingAttemptOutcome.Succeeded, daysAgo: 5),
            ],
        };

        var view = (await world.GetAsync()).Value;

        Assert.Equal(30, view.DailyProcessing.Count);
        Assert.Equal(new DateOnly(2026, 8, 19), view.DailyProcessing[0].Date);
        Assert.Equal(new DateOnly(2026, 9, 17), view.DailyProcessing[^1].Date);

        var today = view.DailyProcessing[^1];
        Assert.Equal(2, today.Processed);
        Assert.Equal(1, today.Failed);

        var fiveDaysAgo = Assert.Single(
            view.DailyProcessing,
            day => day.Date == new DateOnly(2026, 9, 12));
        Assert.Equal(1, fiveDaysAgo.Processed);
        Assert.Equal(0, fiveDaysAgo.Failed);

        var quietDay = Assert.Single(view.DailyProcessing, day => day.Date == new DateOnly(2026, 9, 1));
        Assert.Equal(0, quietDay.Processed);
        Assert.Equal(0, quietDay.Failed);
    }

    [Fact]
    public async Task Every_worker_is_listed_and_one_that_has_not_run_is_null()
    {
        var world = new World();

        world.Heartbeats.Set(WorkerNames.ReceiptProcessing, Now.AddSeconds(-42), succeeded: true);
        world.Heartbeats.Set(WorkerNames.QuotaRenewal, Now.AddMinutes(-6), succeeded: false);

        var view = (await world.GetAsync()).Value;

        Assert.Equal(WorkerNames.All, view.Workers.Select(worker => worker.Name).ToArray());

        var processing = Assert.Single(view.Workers, worker => worker.Name == WorkerNames.ReceiptProcessing);
        Assert.Equal(Now.AddSeconds(-42), processing.LastRunAtUtc);
        Assert.True(processing.LastRunSucceeded);
        Assert.Equal(42, processing.SecondsSinceLastRun);

        var renewal = Assert.Single(view.Workers, worker => worker.Name == WorkerNames.QuotaRenewal);
        Assert.False(renewal.LastRunSucceeded);

        var geocoding = Assert.Single(view.Workers, worker => worker.Name == WorkerNames.MerchantGeocoding);
        Assert.Null(geocoding.LastRunAtUtc);
        Assert.Null(geocoding.LastRunSucceeded);
        Assert.Null(geocoding.SecondsSinceLastRun);
    }

    [Fact]
    public async Task Uptime_is_measured_from_when_heartbeat_tracking_began()
    {
        var world = new World();

        world.Heartbeats.SetStart(Now.AddHours(-3));

        var view = (await world.GetAsync()).Value;

        Assert.Equal(Now.AddHours(-3), view.StartedAtUtc);
        Assert.Equal(TimeSpan.FromHours(3), view.Uptime);
    }

    [Fact]
    public async Task The_quota_gauge_reports_the_remaining_pages_and_zero_once_the_provider_is_spent()
    {
        var world = new World();

        world.ReadModel.Data = world.ReadModel.Data with
        {
            Quota = new AdminQuotaGauge(500, 470, 8, ProviderReportedExhausted: false, UsersWithUsage: 12, UsersAtCap: 3),
        };

        var open = (await world.GetAsync()).Value;
        Assert.Equal("2026-09", open.Quota.PeriodKey);
        Assert.Equal(22, open.Quota.RemainingPages);
        Assert.Equal(12, open.Quota.UsersWithUsage);
        Assert.Equal(3, open.Quota.UsersAtCap);

        world.ReadModel.Data = world.ReadModel.Data with
        {
            Quota = world.ReadModel.Data.Quota with { ProviderReportedExhausted = true },
        };

        var spent = (await world.GetAsync()).Value;
        Assert.Equal(0, spent.Quota.RemainingPages);
        Assert.True(spent.Quota.ProviderReportedExhausted);
    }

    private static AdminProcessingAttemptRecord Attempt(ProcessingAttemptOutcome outcome, int daysAgo) =>
        new(Now.AddDays(-daysAgo), outcome);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IAdminDashboardReadModel>(ReadModel);
            services.AddSingleton<IWorkerHeartbeatRegistry>(Heartbeats);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminDashboardReadModel ReadModel { get; } = new();

        public FakeWorkerHeartbeatRegistry Heartbeats { get; } = new(Now);

        public Task<Result<AdminDashboardView>> GetAsync(CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new GetAdminDashboard(), cancellationToken);
    }
}
