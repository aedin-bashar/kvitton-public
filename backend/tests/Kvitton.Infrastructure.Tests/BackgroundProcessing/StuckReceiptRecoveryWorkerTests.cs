using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Infrastructure.BackgroundProcessing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

public class StuckReceiptRecoveryWorkerTests
{
    private static readonly TimeSpan LongInterval = TimeSpan.FromHours(1);

    private static readonly TimeSpan NoWait = TimeSpan.FromMilliseconds(1);

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task It_looks_for_abandoned_claims_before_it_waits()
    {
        var dispatcher = StubRecoveryDispatcher.Recovering(requeued: 1, failed: 2);

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(1, dispatcher.Passes);
    }

    [Fact]
    public async Task The_pass_carries_the_configured_timeout()
    {
        var dispatcher = StubRecoveryDispatcher.FindingNothing();

        await using var worker = Start(dispatcher, timeoutMinutes: 45);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(TimeSpan.FromMinutes(45), Assert.Single(dispatcher.Timeouts));
    }

    [Fact]
    public void The_cadence_is_ten_minutes_and_shorter_than_the_default_timeout()
    {
        var shippedTimeout = TimeSpan.FromMinutes(
            new BackgroundProcessingOptions().StuckReceiptTimeoutMinutes);

        Assert.Equal(TimeSpan.FromMinutes(10), StuckReceiptRecoveryWorker.DefaultInterval);
        Assert.True(
            StuckReceiptRecoveryWorker.DefaultInterval < shippedTimeout,
            $"The cadence ({StuckReceiptRecoveryWorker.DefaultInterval}) is not shorter than the "
            + $"timeout ({shippedTimeout}).");
    }

    [Fact]
    public async Task The_pass_carries_the_hosts_stopping_token()
    {
        var dispatcher = StubRecoveryDispatcher.FindingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.All(dispatcher.Tokens, token => Assert.True(token.CanBeCanceled));
    }

    [Fact]
    public async Task Turning_processing_off_stops_the_worker_before_its_first_pass()
    {
        var dispatcher = StubRecoveryDispatcher.FindingNothing();

        await using var worker = Start(dispatcher, enabled: false);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.Equal(0, dispatcher.Passes);
    }

    [Fact]
    public async Task A_pass_that_threw_is_logged_and_the_next_one_still_runs()
    {
        var dispatcher = StubRecoveryDispatcher.ThrowingOnce();

        await using var worker = Start(dispatcher, interval: NoWait, stopAfterSecondPass: true);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The worker stopped after {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task A_refused_pass_does_not_stop_the_worker()
    {
        var dispatcher = StubRecoveryDispatcher.Failing(Error.From("receipt.not_found"));

        await using var worker = Start(dispatcher, interval: NoWait, stopAfterSecondPass: true);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The worker stopped after {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task A_full_batch_does_not_start_another_pass()
    {
        var dispatcher = StubRecoveryDispatcher.Recovering(requeued: 0, failed: 20);

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(1, dispatcher.Passes);
    }

    [Fact]
    public async Task A_stopping_host_ends_the_loop()
    {
        var dispatcher = StubRecoveryDispatcher.FindingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        await worker.Service.StopAsync(CancellationToken.None).ConfigureAwait(true);

        Assert.True(worker.Service.ExecuteTask!.IsCompleted);
        Assert.Equal(1, dispatcher.Passes);
    }

    private static RunningWorker Start(
        StubRecoveryDispatcher dispatcher,
        TimeSpan? interval = null,
        int timeoutMinutes = 15,
        bool enabled = true,
        bool stopAfterSecondPass = false)
    {
        var services = new ServiceCollection()
            .AddScoped<IDispatcher>(_ => dispatcher)
            .BuildServiceProvider();

        var worker = new StuckReceiptRecoveryWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new BackgroundProcessingOptions
            {
                ProcessingPollSeconds = 3600,
                StuckReceiptTimeoutMinutes = timeoutMinutes,
                Enabled = enabled,
            }),
            new WorkerHeartbeatRegistry(TimeProvider.System),
            NullLogger<StuckReceiptRecoveryWorker>.Instance,
            interval ?? LongInterval);

        if (stopAfterSecondPass)
        {
            dispatcher.OnPass = () =>
            {
                if (dispatcher.Passes is 2)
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

    private sealed class RunningWorker : IAsyncDisposable
    {
        private readonly ServiceProvider _services;

        public RunningWorker(StuckReceiptRecoveryWorker worker, ServiceProvider services)
        {
            Service = worker;
            _services = services;

            worker.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        public StuckReceiptRecoveryWorker Service { get; }

        public async ValueTask DisposeAsync()
        {
            await Service.StopAsync(CancellationToken.None).ConfigureAwait(false);

            Service.Dispose();

            await _services.DisposeAsync().ConfigureAwait(false);
        }
    }
}
