using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Quotas;
using Kvitton.Infrastructure.BackgroundProcessing;
using Kvitton.Infrastructure.Quotas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

public class QuotaRenewalWorkerTests
{
    private const int LongInterval = 60;

    private const int NoWait = 0;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static readonly DateTimeOffset Instant = new(2026, 8, 7, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task It_opens_the_month_before_it_waits()
    {
        var renewal = StubQuotaPeriodRenewal.OpeningOnce();

        await using var worker = Start(renewal);

        await Within(renewal.First.Task).ConfigureAwait(true);

        Assert.Equal(1, renewal.Passes);
    }

    [Fact]
    public async Task The_pass_is_made_with_the_clocks_instant()
    {
        var renewal = StubQuotaPeriodRenewal.AlreadyOpen();

        await using var worker = Start(renewal);

        await Within(renewal.First.Task).ConfigureAwait(true);

        Assert.Equal(Instant, Assert.Single(renewal.Instants));
    }

    [Fact]
    public async Task The_pass_carries_the_hosts_stopping_token()
    {
        var renewal = StubQuotaPeriodRenewal.AlreadyOpen();

        await using var worker = Start(renewal);

        await Within(renewal.First.Task).ConfigureAwait(true);

        Assert.All(renewal.Tokens, token => Assert.True(token.CanBeCanceled));
    }

    [Fact]
    public async Task Turning_processing_off_stops_the_worker_before_its_first_pass()
    {
        var renewal = StubQuotaPeriodRenewal.AlreadyOpen();

        await using var worker = Start(renewal, enabled: false);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.Equal(0, renewal.Passes);
    }

    [Fact]
    public async Task A_pass_that_threw_is_logged_and_the_next_one_still_runs()
    {
        var renewal = StubQuotaPeriodRenewal.ThrowingOnce();

        await using var worker = Start(renewal, intervalMinutes: NoWait, stopAfterSecondPass: true);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(renewal.Passes >= 2, $"The worker stopped after {renewal.Passes} pass(es).");
    }

    [Fact]
    public async Task The_wait_between_passes_comes_from_the_quota_section()
    {
        var renewal = StubQuotaPeriodRenewal.AlreadyOpen();

        await using var worker = Start(renewal, intervalMinutes: NoWait, stopAfterSecondPass: true);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(renewal.Passes >= 2, $"The worker made {renewal.Passes} pass(es).");
    }

    [Fact]
    public async Task A_stopping_host_ends_the_loop()
    {
        var renewal = StubQuotaPeriodRenewal.AlreadyOpen();

        await using var worker = Start(renewal);

        await Within(renewal.First.Task).ConfigureAwait(true);

        await worker.Service.StopAsync(CancellationToken.None).ConfigureAwait(true);

        Assert.True(worker.Service.ExecuteTask!.IsCompleted);
        Assert.Equal(1, renewal.Passes);
    }

    private static RunningWorker Start(
        StubQuotaPeriodRenewal renewal,
        int intervalMinutes = LongInterval,
        bool enabled = true,
        bool stopAfterSecondPass = false)
    {
        var services = new ServiceCollection()
            .AddScoped<IQuotaPeriodRenewalService>(_ => renewal)
            .AddScoped<IClock>(_ => new FixedClock(Instant))
            .BuildServiceProvider();

        var worker = new QuotaRenewalWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new BackgroundProcessingOptions
            {
                ProcessingPollSeconds = 3600,
                Enabled = enabled,
            }),
            Options.Create(new ReceiptAnalysisQuotaOptions
            {
                RetryCheckIntervalMinutes = intervalMinutes,
            }),
            new WorkerHeartbeatRegistry(TimeProvider.System),
            NullLogger<QuotaRenewalWorker>.Instance);

        if (stopAfterSecondPass)
        {
            renewal.OnPass = () =>
            {
                if (renewal.Passes is 2)
                {
                    _ = worker.StopAsync(CancellationToken.None);
                }
            };
        }

        return new RunningWorker(worker, services);
    }

    private static async Task Within(Task work)
    {
        var finished = await Task.WhenAny(work, Task.Delay(Patience)).ConfigureAwait(true);

        Assert.True(
            ReferenceEquals(finished, work),
            $"The worker did nothing within {Patience.TotalSeconds:0} seconds.");

        await work.ConfigureAwait(true);
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTimeOffset now) => UtcNow = now;

        public DateTimeOffset UtcNow { get; }
    }

    private sealed class RunningWorker : IAsyncDisposable
    {
        private readonly ServiceProvider _services;

        public RunningWorker(QuotaRenewalWorker worker, ServiceProvider services)
        {
            Service = worker;
            _services = services;

            worker.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        public QuotaRenewalWorker Service { get; }

        public async ValueTask DisposeAsync()
        {
            await Service.StopAsync(CancellationToken.None).ConfigureAwait(false);

            Service.Dispose();

            await _services.DisposeAsync().ConfigureAwait(false);
        }
    }
}
