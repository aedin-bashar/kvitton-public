using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Infrastructure.BackgroundProcessing;
using Kvitton.Infrastructure.Geocoding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

public class MerchantGeocodingWorkerTests
{
    private static readonly TimeSpan LongInterval = TimeSpan.FromHours(1);

    private static readonly TimeSpan NoWait = TimeSpan.FromMilliseconds(1);

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task It_looks_for_pending_merchants_before_it_waits()
    {
        var dispatcher = StubGeocodingDispatcher.Geocoding(succeeded: 1, notFound: 0, failed: 0);

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(1, dispatcher.Passes);
    }

    [Fact]
    public void The_cadence_is_five_minutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), MerchantGeocodingWorker.DefaultInterval);
    }

    [Fact]
    public async Task The_pass_carries_the_hosts_stopping_token()
    {
        var dispatcher = StubGeocodingDispatcher.FindingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.All(dispatcher.Tokens, token => Assert.True(token.CanBeCanceled));
    }

    [Fact]
    public async Task Turning_background_processing_off_stops_the_worker_before_its_first_pass()
    {
        var dispatcher = StubGeocodingDispatcher.FindingNothing();

        await using var worker = Start(dispatcher, processingEnabled: false);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.Equal(0, dispatcher.Passes);
    }

    [Fact]
    public async Task Turning_geocoding_off_stops_the_worker_before_its_first_pass()
    {
        var dispatcher = StubGeocodingDispatcher.FindingNothing();

        await using var worker = Start(dispatcher, geocodingEnabled: false);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.Equal(0, dispatcher.Passes);
    }

    [Fact]
    public async Task A_pass_that_threw_is_logged_and_the_next_one_still_runs()
    {
        var dispatcher = StubGeocodingDispatcher.ThrowingOnce();

        await using var worker = Start(dispatcher, interval: NoWait, stopAfterSecondPass: true);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The worker stopped after {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task A_refused_pass_does_not_stop_the_worker()
    {
        var dispatcher = StubGeocodingDispatcher.Failing(Error.From("merchant.not_found"));

        await using var worker = Start(dispatcher, interval: NoWait, stopAfterSecondPass: true);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The worker stopped after {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task A_full_batch_does_not_start_another_pass()
    {
        var dispatcher = StubGeocodingDispatcher.Geocoding(succeeded: 20, notFound: 0, failed: 0);

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(1, dispatcher.Passes);
    }

    [Fact]
    public async Task A_stopping_host_ends_the_loop()
    {
        var dispatcher = StubGeocodingDispatcher.FindingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        await worker.Service.StopAsync(CancellationToken.None).ConfigureAwait(true);

        Assert.True(worker.Service.ExecuteTask!.IsCompleted);
        Assert.Equal(1, dispatcher.Passes);
    }

    [Fact]
    public async Task A_read_receipt_starts_a_pass_without_waiting_for_the_interval()
    {
        var dispatcher = StubGeocodingDispatcher.FindingNothing();
        using var signal = new MerchantGeocodingSignal();

        await using var worker = Start(dispatcher, stopAfterSecondPass: true, signal: signal);

        await Within(dispatcher.First.Task).ConfigureAwait(true);
        signal.Request();

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.Equal(2, dispatcher.Passes);
    }

    [Fact]
    public async Task Requests_made_before_a_pass_are_merged_into_one()
    {
        using var signal = new MerchantGeocodingSignal();

        signal.Request();
        signal.Request();

        await Within(signal.WaitAsync(LongInterval, CancellationToken.None)).ConfigureAwait(true);

        using var stop = new CancellationTokenSource();
        var second = signal.WaitAsync(LongInterval, stop.Token);
        Assert.False(second.IsCompleted);

        await stop.CancelAsync().ConfigureAwait(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second).ConfigureAwait(true);
    }

    private static RunningWorker Start(
        StubGeocodingDispatcher dispatcher,
        TimeSpan? interval = null,
        bool processingEnabled = true,
        bool geocodingEnabled = true,
        bool stopAfterSecondPass = false,
        MerchantGeocodingSignal? signal = null)
    {
        var services = new ServiceCollection()
            .AddScoped<IDispatcher>(_ => dispatcher)
            .BuildServiceProvider();

        var worker = new MerchantGeocodingWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new BackgroundProcessingOptions { Enabled = processingEnabled }),
            Options.Create(new GeocodingOptions { Enabled = geocodingEnabled }),
            new WorkerHeartbeatRegistry(TimeProvider.System),
            signal ?? new MerchantGeocodingSignal(),
            NullLogger<MerchantGeocodingWorker>.Instance,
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

        public RunningWorker(MerchantGeocodingWorker worker, ServiceProvider services)
        {
            Service = worker;
            _services = services;

            worker.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        public MerchantGeocodingWorker Service { get; }

        public async ValueTask DisposeAsync()
        {
            await Service.StopAsync(CancellationToken.None).ConfigureAwait(false);

            Service.Dispose();

            await _services.DisposeAsync().ConfigureAwait(false);
        }
    }
}
