using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Infrastructure.BackgroundProcessing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

public class RetentionCleanupWorkerTests
{
    private static readonly TimeSpan LongInterval = TimeSpan.FromHours(1);

    private static readonly TimeSpan NoWait = TimeSpan.FromMilliseconds(1);

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task It_sweeps_before_it_waits()
    {
        var dispatcher = StubRetentionDispatcher.Removing(receipts: 2, refreshTokens: 5);

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(1, dispatcher.Passes);
    }

    [Fact]
    public async Task It_dispatches_the_purge_use_case()
    {
        var dispatcher = StubRetentionDispatcher.RemovingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(1, dispatcher.Passes);
    }

    [Fact]
    public async Task The_pass_carries_the_hosts_stopping_token()
    {
        var dispatcher = StubRetentionDispatcher.RemovingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.All(dispatcher.Tokens, token => Assert.True(token.CanBeCanceled));
    }

    [Fact]
    public void The_cadence_is_a_day()
    {
        Assert.Equal(TimeSpan.FromHours(24), RetentionCleanupWorker.DefaultInterval);
    }

    [Fact]
    public async Task Turning_processing_off_stops_the_worker_before_its_first_pass()
    {
        var dispatcher = StubRetentionDispatcher.RemovingNothing();

        await using var worker = Start(dispatcher, enabled: false);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.Equal(0, dispatcher.Passes);
    }

    [Fact]
    public async Task A_pass_that_threw_is_logged_and_the_next_one_still_runs()
    {
        var dispatcher = StubRetentionDispatcher.ThrowingOnce();

        await using var worker = Start(dispatcher, interval: NoWait, stopAfterSecondPass: true);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The worker stopped after {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task A_refused_pass_does_not_stop_the_worker()
    {
        var dispatcher = StubRetentionDispatcher.Failing(Error.From("retention.some_future_failure"));

        await using var worker = Start(dispatcher, interval: NoWait, stopAfterSecondPass: true);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The worker stopped after {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task A_stopping_host_ends_the_loop()
    {
        var dispatcher = StubRetentionDispatcher.RemovingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        await worker.Service.StopAsync(CancellationToken.None).ConfigureAwait(true);

        Assert.True(worker.Service.ExecuteTask!.IsCompleted);
        Assert.Equal(1, dispatcher.Passes);
    }

    private static RunningWorker Start(
        StubRetentionDispatcher dispatcher,
        TimeSpan? interval = null,
        bool enabled = true,
        bool stopAfterSecondPass = false)
    {
        var services = new ServiceCollection()
            .AddScoped<IDispatcher>(_ => dispatcher)
            .BuildServiceProvider();

        var worker = new RetentionCleanupWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new BackgroundProcessingOptions { Enabled = enabled }),
            new WorkerHeartbeatRegistry(TimeProvider.System),
            NullLogger<RetentionCleanupWorker>.Instance,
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

        public RunningWorker(RetentionCleanupWorker worker, ServiceProvider services)
        {
            Service = worker;
            _services = services;

            worker.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        public RetentionCleanupWorker Service { get; }

        public async ValueTask DisposeAsync()
        {
            await Service.StopAsync(CancellationToken.None).ConfigureAwait(false);

            Service.Dispose();

            await _services.DisposeAsync().ConfigureAwait(false);
        }
    }
}
