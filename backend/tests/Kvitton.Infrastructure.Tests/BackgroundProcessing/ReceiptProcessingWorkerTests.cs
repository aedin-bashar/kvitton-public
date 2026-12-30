using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.BackgroundProcessing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

public class ReceiptProcessingWorkerTests
{
    private const int LongPoll = 60;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_pass_drains_the_whole_queue()
    {
        var queue = StubReceiptQueue.Holding(3);
        var dispatcher = StubDispatcher.Extracting();

        await using var worker = Start(queue, dispatcher);

        await Within(queue.Emptied.Task).ConfigureAwait(true);

        Assert.Equal(3, dispatcher.Sent.Count);

        Assert.Equal(4, queue.Reads);
    }

    [Fact]
    public async Task A_read_receipt_requests_geocoding()
    {
        var queue = StubReceiptQueue.Holding(1);
        using var geocoding = new MerchantGeocodingSignal();

        await using var worker = Start(queue, StubDispatcher.Extracting(), geocoding: geocoding);

        await Within(geocoding.WaitAsync(Timeout.InfiniteTimeSpan, CancellationToken.None)).ConfigureAwait(true);
    }

    [Fact]
    public async Task A_receipt_that_was_not_read_does_not_request_geocoding()
    {
        var queue = StubReceiptQueue.Holding(1);
        var dispatcher = StubDispatcher.Answering(
            ReceiptProcessingResult.Failed(ReceiptFailureReason.UnreadableImage));
        using var geocoding = new MerchantGeocodingSignal();

        await using var worker = Start(queue, dispatcher, geocoding: geocoding);

        await Within(queue.Emptied.Task).ConfigureAwait(true);

        using var stop = new CancellationTokenSource();
        var requested = geocoding.WaitAsync(Timeout.InfiniteTimeSpan, stop.Token);
        Assert.False(requested.IsCompleted);

        await stop.CancelAsync().ConfigureAwait(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => requested).ConfigureAwait(true);
    }

    [Fact]
    public async Task The_receipt_and_its_owner_travel_together()
    {
        var queue = StubReceiptQueue.Holding(1);
        var dispatcher = StubDispatcher.Extracting();

        await using var worker = Start(queue, dispatcher);

        await Within(queue.Emptied.Task).ConfigureAwait(true);

        var sent = Assert.Single(dispatcher.Sent);

        Assert.NotEqual(default, sent.Id);
        Assert.NotEqual(Guid.Empty, sent.UserId);
    }

    [Fact]
    public async Task An_empty_queue_costs_one_read()
    {
        var queue = StubReceiptQueue.Holding(0);
        var dispatcher = StubDispatcher.Extracting();

        await using var worker = Start(queue, dispatcher);

        await Within(queue.Emptied.Task).ConfigureAwait(true);

        Assert.Equal(1, queue.Reads);
        Assert.Empty(dispatcher.Sent);
    }

    [Fact]
    public async Task A_completed_pass_records_a_successful_heartbeat()
    {
        var queue = StubReceiptQueue.Holding(0);
        var dispatcher = StubDispatcher.Extracting();

        await using var worker = Start(queue, dispatcher);

        await Within(queue.Emptied.Task).ConfigureAwait(true);

        var beat = Assert.Single(
            worker.Heartbeats.Snapshot(),
            heartbeat => heartbeat.Worker == WorkerNames.ReceiptProcessing);

        Assert.True(beat.LastRunSucceeded);
    }

    [Fact]
    public async Task A_pass_that_threw_records_a_failed_heartbeat()
    {
        var queue = StubReceiptQueue.Deep();
        var dispatcher = StubDispatcher.ThrowingOnce();

        await using var worker = Start(queue, dispatcher, pollSeconds: 3600);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        await WaitForHeartbeat(worker.Heartbeats, WorkerNames.ReceiptProcessing).ConfigureAwait(true);

        var beat = Assert.Single(
            worker.Heartbeats.Snapshot(),
            heartbeat => heartbeat.Worker == WorkerNames.ReceiptProcessing);

        Assert.False(beat.LastRunSucceeded);
    }

    private static async Task WaitForHeartbeat(WorkerHeartbeatRegistry heartbeats, string worker)
    {
        var deadline = DateTime.UtcNow + Patience;

        while (DateTime.UtcNow < deadline)
        {
            if (heartbeats.Snapshot().Any(beat => beat.Worker == worker))
            {
                return;
            }

            await Task.Delay(20).ConfigureAwait(true);
        }

        Assert.Fail($"No heartbeat from {worker} within {Patience.TotalSeconds:0} seconds.");
    }

    [Theory]
    [InlineData(ReceiptWaitingReason.MonthlyFreeQuotaExhausted)]
    [InlineData(ReceiptWaitingReason.ProviderUnavailable)]
    public async Task Waiting_on_the_month_ends_the_pass(ReceiptWaitingReason reason)
    {
        var queue = StubReceiptQueue.Deep();
        var dispatcher = StubDispatcher.Answering(ReceiptProcessingResult.Waiting(reason));

        await using var worker = Start(queue, dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Single(dispatcher.Sent);
        Assert.Equal(1, queue.Reads);
    }

    [Fact]
    public async Task A_users_own_cap_does_not_stop_the_queue()
    {
        var capped = Guid.NewGuid();
        var other = Guid.NewGuid();

        var queue = StubReceiptQueue.Of(capped, capped, other);
        var dispatcher = StubDispatcher.Capping(capped);

        await using var worker = Start(queue, dispatcher);

        await Within(queue.Emptied.Task).ConfigureAwait(true);

        Assert.Equal(3, dispatcher.Sent.Count);
        Assert.Equal(other, dispatcher.Sent[^1].UserId);
    }

    [Fact]
    public async Task A_queue_of_nothing_but_capped_receipts_still_empties()
    {
        var capped = Guid.NewGuid();

        var queue = StubReceiptQueue.Of(capped, capped, capped);
        var dispatcher = StubDispatcher.Capping(capped);

        await using var worker = Start(queue, dispatcher);

        await Within(queue.Emptied.Task).ConfigureAwait(true);

        Assert.Equal(3, dispatcher.Sent.Count);
        Assert.Equal(4, queue.Reads);
    }

    [Fact]
    public async Task A_contended_ledger_ends_the_pass()
    {
        var queue = StubReceiptQueue.Deep();
        var dispatcher = StubDispatcher.Answering(ReceiptProcessingResult.Contended());

        await using var worker = Start(queue, dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Single(dispatcher.Sent);
        Assert.Equal(1, queue.Reads);
    }

    [Theory]
    [MemberData(nameof(OutcomesThatContinue))]
    public async Task An_outcome_that_emptied_the_queue_keeps_the_pass_going(
        ReceiptProcessingResult result)
    {
        var queue = StubReceiptQueue.Holding(2);
        var dispatcher = StubDispatcher.Answering(result);

        await using var worker = Start(queue, dispatcher);

        await Within(queue.Emptied.Task).ConfigureAwait(true);

        Assert.Equal(2, dispatcher.Sent.Count);
    }

    public static TheoryData<ReceiptProcessingResult> OutcomesThatContinue() =>
    [
        ReceiptProcessingResult.Failed(ReceiptFailureReason.UnreadableImage),
        ReceiptProcessingResult.NotProcessable(ReceiptStatus.Processing),
    ];

    [Fact]
    public async Task A_failed_result_ends_the_pass()
    {
        var queue = StubReceiptQueue.Deep();
        var dispatcher = StubDispatcher.Failing(ReceiptErrors.NotFound);

        await using var worker = Start(queue, dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Single(dispatcher.Sent);
        Assert.Equal(1, queue.Reads);
    }

    [Fact]
    public async Task A_pass_that_threw_is_retried_on_the_next_tick()
    {
        var queue = StubReceiptQueue.Holding(2);
        var dispatcher = StubDispatcher.ThrowingOnce();

        await using var worker = Start(queue, dispatcher, pollSeconds: 1);

        await Within(dispatcher.Second.Task).ConfigureAwait(true);

        Assert.Equal(2, dispatcher.Sent.Count);
        Assert.NotNull(worker.Service.ExecuteTask);
        Assert.False(worker.Service.ExecuteTask!.IsCompleted);
    }

    [Fact]
    public async Task Nothing_is_read_when_processing_is_disabled()
    {
        var queue = StubReceiptQueue.Holding(3);
        var dispatcher = StubDispatcher.Extracting();

        await using var worker = Start(queue, dispatcher, enabled: false);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.Equal(0, queue.Reads);
        Assert.Empty(dispatcher.Sent);
    }

    [Fact]
    public async Task The_stopping_token_reaches_the_queue_read()
    {
        var queue = StubReceiptQueue.Holding(0);
        var dispatcher = StubDispatcher.Extracting();

        await using var worker = Start(queue, dispatcher);

        await Within(queue.Emptied.Task).ConfigureAwait(true);

        Assert.All(queue.Tokens, token => Assert.True(token.CanBeCanceled));
    }

    [Fact]
    public async Task Shutdown_waits_for_the_current_dispatch_and_leaves_the_next_receipt_queued()
    {
        var queue = StubReceiptQueue.Holding(2);
        var dispatcher = new PausedDispatcher();
        await using var worker = Start(queue, dispatcher);
        using var deadline = new CancellationTokenSource(Patience);
        await Within(dispatcher.Started.Task);

        var stopping = worker.Service.StopAsync(deadline.Token);
        try
        {
            Assert.False(stopping.IsCompleted);
            Assert.False(dispatcher.Token.IsCancellationRequested);
        }
        finally
        {
            dispatcher.Resume.TrySetResult();
        }

        await Within(stopping);
        Assert.True(dispatcher.Completed);
        Assert.Equal(1, queue.Reads);
    }

    [Fact]
    public async Task Shutdown_deadline_cancels_the_active_dispatch()
    {
        var queue = StubReceiptQueue.Holding(2);
        var dispatcher = new PausedDispatcher();
        await using var worker = Start(queue, dispatcher);
        using var deadline = new CancellationTokenSource(Patience);
        await Within(dispatcher.Started.Task);

        try
        {
            var stopping = worker.Service.StopAsync(deadline.Token);
            await deadline.CancelAsync();
            await Within(stopping);
            Assert.True(dispatcher.Token.IsCancellationRequested);
            await Within(worker.Service.ExecuteTask!);
            Assert.False(dispatcher.Completed);
            Assert.Equal(1, queue.Reads);
        }
        finally
        {
            dispatcher.Resume.TrySetResult();
        }
    }

    [Fact]
    public async Task A_stopping_host_ends_the_drain_between_receipts()
    {
        var queue = StubReceiptQueue.Deep();
        var dispatcher = StubDispatcher.Extracting();

        await using var worker = Start(
            queue,
            dispatcher,
            before: service => queue.OnRead = () =>
            {
                if (queue.Reads is 3)
                {
                    _ = service.StopAsync(CancellationToken.None);
                }
            });

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.Equal(3, queue.Reads);
        Assert.Equal(2, dispatcher.Sent.Count);
    }

    private sealed class PausedDispatcher : IDispatcher
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken Token { get; private set; }
        public bool Completed { get; private set; }

        public async Task<TResponse> SendAsync<TResponse>(
            IRequest<TResponse> request,
            CancellationToken cancellationToken = default)
            where TResponse : IFailable<TResponse>
        {
            Assert.IsType<ProcessReceipt>(request);
            Token = cancellationToken;
            Started.TrySetResult();
            await Resume.Task.WaitAsync(cancellationToken);
            Completed = true;
            Result<ReceiptProcessingResult> result = ReceiptProcessingResult.Extracted();
            return (TResponse)(object)result;
        }
    }

    private static RunningWorker Start(
        IReceiptRepository queue,
        IDispatcher dispatcher,
        int pollSeconds = LongPoll,
        bool enabled = true,
        Action<ReceiptProcessingWorker>? before = null,
        MerchantGeocodingSignal? geocoding = null)
    {
        var services = new ServiceCollection()
            .AddScoped(_ => queue)
            .AddScoped(_ => dispatcher)
            .BuildServiceProvider();

        var options = Options.Create(new BackgroundProcessingOptions
        {
            ProcessingPollSeconds = pollSeconds,
            Enabled = enabled,
        });

        var heartbeats = new WorkerHeartbeatRegistry(TimeProvider.System);

        var worker = new ReceiptProcessingWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            options,
            heartbeats,
            geocoding ?? new MerchantGeocodingSignal(),
            NullLogger<ReceiptProcessingWorker>.Instance);

        before?.Invoke(worker);

        return new RunningWorker(worker, services, heartbeats);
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

        public RunningWorker(
            ReceiptProcessingWorker worker,
            ServiceProvider services,
            WorkerHeartbeatRegistry heartbeats)
        {
            Service = worker;
            Heartbeats = heartbeats;
            _services = services;

            worker.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        public ReceiptProcessingWorker Service { get; }

        public WorkerHeartbeatRegistry Heartbeats { get; }

        public async ValueTask DisposeAsync()
        {
            await Service.StopAsync(CancellationToken.None).ConfigureAwait(false);

            Service.Dispose();

            await _services.DisposeAsync().ConfigureAwait(false);
        }
    }
}
