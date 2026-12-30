using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Infrastructure.BackgroundProcessing;
using Kvitton.Infrastructure.Quotas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

public class WaitingReceiptSchedulerTests
{
    private const int LongInterval = 60;

    private const int NoWait = 0;

    private const int RequeueBatch = 100;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task It_looks_at_the_waiting_receipts_before_it_waits()
    {
        var dispatcher = StubRequeueDispatcher.Requeueing(count: 3);

        await using var scheduler = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(1, dispatcher.Passes);
    }

    [Fact]
    public async Task A_full_batch_does_not_start_another_pass()
    {
        var dispatcher = StubRequeueDispatcher.Requeueing(count: RequeueBatch);

        await using var scheduler = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(1, dispatcher.Passes);
    }

    [Fact]
    public async Task The_pass_carries_the_hosts_stopping_token()
    {
        var dispatcher = StubRequeueDispatcher.Requeueing();

        await using var scheduler = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.All(dispatcher.Tokens, token => Assert.True(token.CanBeCanceled));
    }

    [Fact]
    public async Task Turning_processing_off_stops_the_scheduler_before_its_first_pass()
    {
        var dispatcher = StubRequeueDispatcher.Requeueing();

        await using var scheduler = Start(dispatcher, enabled: false);

        await Within(scheduler.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.Equal(0, dispatcher.Passes);
    }

    [Fact]
    public async Task A_pass_that_threw_is_logged_and_the_next_one_still_runs()
    {
        var dispatcher = StubRequeueDispatcher.ThrowingOnce();

        await using var scheduler = Start(dispatcher, intervalMinutes: NoWait, stopAfterSecondPass: true);

        await Within(scheduler.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The scheduler stopped after {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task A_refused_pass_does_not_stop_the_scheduler()
    {
        var dispatcher = StubRequeueDispatcher.Failing(Error.From("receipt.not_found"));

        await using var scheduler = Start(dispatcher, intervalMinutes: NoWait, stopAfterSecondPass: true);

        await Within(scheduler.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The scheduler stopped after {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task The_wait_between_passes_comes_from_the_quota_section()
    {
        var dispatcher = StubRequeueDispatcher.Requeueing();

        await using var scheduler = Start(dispatcher, intervalMinutes: NoWait, stopAfterSecondPass: true);

        await Within(scheduler.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The scheduler made {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task A_stopping_host_ends_the_loop()
    {
        var dispatcher = StubRequeueDispatcher.Requeueing();

        await using var scheduler = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        await scheduler.Service.StopAsync(CancellationToken.None).ConfigureAwait(true);

        Assert.True(scheduler.Service.ExecuteTask!.IsCompleted);
        Assert.Equal(1, dispatcher.Passes);
    }

    private static RunningScheduler Start(
        StubRequeueDispatcher dispatcher,
        int intervalMinutes = LongInterval,
        bool enabled = true,
        bool stopAfterSecondPass = false)
    {
        var services = new ServiceCollection()
            .AddScoped<IDispatcher>(_ => dispatcher)
            .BuildServiceProvider();

        var scheduler = new WaitingReceiptScheduler(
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
            NullLogger<WaitingReceiptScheduler>.Instance);

        if (stopAfterSecondPass)
        {
            dispatcher.OnPass = () =>
            {
                if (dispatcher.Passes is 2)
                {
                    _ = scheduler.StopAsync(CancellationToken.None);
                }
            };
        }

        return new RunningScheduler(scheduler, services);
    }

    private static async Task Within(Task work)
    {
        var finished = await Task.WhenAny(work, Task.Delay(Patience)).ConfigureAwait(true);

        Assert.True(
            ReferenceEquals(finished, work),
            $"The scheduler did nothing within {Patience.TotalSeconds:0} seconds.");

        await work.ConfigureAwait(true);
    }

    private sealed class RunningScheduler : IAsyncDisposable
    {
        private readonly ServiceProvider _services;

        public RunningScheduler(WaitingReceiptScheduler scheduler, ServiceProvider services)
        {
            Service = scheduler;
            _services = services;

            scheduler.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        public WaitingReceiptScheduler Service { get; }

        public async ValueTask DisposeAsync()
        {
            await Service.StopAsync(CancellationToken.None).ConfigureAwait(false);

            Service.Dispose();

            await _services.DisposeAsync().ConfigureAwait(false);
        }
    }
}
