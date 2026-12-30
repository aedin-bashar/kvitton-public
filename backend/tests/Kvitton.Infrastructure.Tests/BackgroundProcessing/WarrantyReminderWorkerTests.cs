using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Infrastructure.BackgroundProcessing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

public class WarrantyReminderWorkerTests
{
    private static readonly TimeOnly EightAm = new(8, 0);
    private static readonly DateTimeOffset Instant = new(2026, 6, 1, 6, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task It_dispatches_the_reminder_use_case()
    {
        var dispatcher = StubReminderDispatcher.SendingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(1, dispatcher.Passes);
    }

    [Fact]
    public async Task The_pass_carries_the_local_date_from_the_clock()
    {
        var dispatcher = StubReminderDispatcher.SendingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.Equal(new DateOnly(2026, 6, 1), Assert.Single(dispatcher.Days));
    }

    [Fact]
    public async Task The_pass_carries_the_hosts_stopping_token()
    {
        var dispatcher = StubReminderDispatcher.SendingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        Assert.All(dispatcher.Tokens, token => Assert.True(token.CanBeCanceled));
    }

    [Fact]
    public async Task Turning_processing_off_stops_the_worker_before_its_first_pass()
    {
        var dispatcher = StubReminderDispatcher.SendingNothing();

        await using var worker = Start(dispatcher, enabled: false);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.Equal(0, dispatcher.Passes);
    }

    [Fact]
    public async Task It_waits_before_its_first_pass()
    {
        var dispatcher = StubReminderDispatcher.SendingNothing();

        await using var worker = Start(dispatcher, delay: _ => TimeSpan.FromHours(1));

        await Task.Delay(TimeSpan.FromMilliseconds(250)).ConfigureAwait(true);

        Assert.Equal(0, dispatcher.Passes);
    }

    [Fact]
    public async Task A_pass_that_threw_is_logged_and_the_next_one_still_runs()
    {
        var dispatcher = StubReminderDispatcher.ThrowingOnce();

        await using var worker = Start(dispatcher, stopAfterSecondPass: true);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The worker stopped after {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task A_refused_pass_does_not_stop_the_worker()
    {
        var dispatcher = StubReminderDispatcher.Failing(Error.From("reminder.some_future_failure"));

        await using var worker = Start(dispatcher, stopAfterSecondPass: true);

        await Within(worker.Service.ExecuteTask!).ConfigureAwait(true);

        Assert.True(dispatcher.Passes >= 2, $"The worker stopped after {dispatcher.Passes} pass(es).");
    }

    [Fact]
    public async Task A_stopping_host_ends_the_loop()
    {
        var dispatcher = StubReminderDispatcher.SendingNothing();

        await using var worker = Start(dispatcher);

        await Within(dispatcher.First.Task).ConfigureAwait(true);

        await worker.Service.StopAsync(CancellationToken.None).ConfigureAwait(true);

        Assert.True(worker.Service.ExecuteTask!.IsCompleted);
    }

    private static RunningWorker Start(
        StubReminderDispatcher dispatcher,
        bool enabled = true,
        bool stopAfterSecondPass = false,
        Func<DateTimeOffset, TimeSpan>? delay = null)
    {
        var services = new ServiceCollection()
            .AddScoped<IDispatcher>(_ => dispatcher)
            .AddScoped<IClock>(_ => new FixedClock(Instant))
            .BuildServiceProvider();

        var waits = 0;
        Func<DateTimeOffset, TimeSpan> defaultDelay = _ =>
            ++waits is 1 ? TimeSpan.Zero : TimeSpan.FromHours(1);

        var worker = new WarrantyReminderWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new BackgroundProcessingOptions { Enabled = enabled }),
            new UtcTimeProvider(Instant),
            new WorkerHeartbeatRegistry(TimeProvider.System),
            NullLogger<WarrantyReminderWorker>.Instance,
            EightAm,
            delay ?? (stopAfterSecondPass ? _ => TimeSpan.FromMilliseconds(1) : defaultDelay));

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

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTimeOffset now) => UtcNow = now;

        public DateTimeOffset UtcNow { get; }
    }

    private sealed class UtcTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public UtcTimeProvider(DateTimeOffset now) => _now = now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class RunningWorker : IAsyncDisposable
    {
        private readonly ServiceProvider _services;

        public RunningWorker(WarrantyReminderWorker worker, ServiceProvider services)
        {
            Service = worker;
            _services = services;

            worker.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        public WarrantyReminderWorker Service { get; }

        public async ValueTask DisposeAsync()
        {
            await Service.StopAsync(CancellationToken.None).ConfigureAwait(false);

            Service.Dispose();

            await _services.DisposeAsync().ConfigureAwait(false);
        }
    }
}

public class DelayUntilNextRun_
{
    private static readonly TimeOnly EightAm = new(8, 0);

    private static readonly TimeZoneInfo PlusOne =
        TimeZoneInfo.CreateCustomTimeZone("kvitton-test-+01", TimeSpan.FromHours(1), "+01", "+01");

    [Fact]
    public void Before_the_send_time_today_the_wait_is_until_today()
    {
        var now = new DateTimeOffset(2026, 6, 1, 5, 0, 0, TimeSpan.Zero);

        var delay = WarrantyReminderWorker.DelayUntilNextRun(now, EightAm, PlusOne);

        Assert.Equal(TimeSpan.FromHours(2), delay);
    }

    [Fact]
    public void After_the_send_time_today_the_wait_is_until_tomorrow()
    {
        var now = new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.Zero);

        var delay = WarrantyReminderWorker.DelayUntilNextRun(now, EightAm, PlusOne);

        Assert.Equal(TimeSpan.FromHours(22), delay);
    }

    [Fact]
    public void Exactly_at_the_send_time_the_wait_is_a_whole_day()
    {
        var now = new DateTimeOffset(2026, 6, 1, 7, 0, 0, TimeSpan.Zero);

        var delay = WarrantyReminderWorker.DelayUntilNextRun(now, EightAm, PlusOne);

        Assert.Equal(TimeSpan.FromDays(1), delay);
    }

    [Fact]
    public void The_wait_is_never_negative()
    {
        var now = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

        var delay = WarrantyReminderWorker.DelayUntilNextRun(now, EightAm, PlusOne);

        Assert.True(delay >= TimeSpan.Zero);
    }

    [Theory]
    [InlineData("2026-03-27T22:00:00Z")]
    [InlineData("2026-03-28T22:00:00Z")]
    [InlineData("2026-10-24T22:00:00Z")]
    [InlineData("2026-07-01T12:00:00Z")]
    public void The_send_always_lands_at_0800_local(string nowText)
    {
        var stockholm = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var now = DateTimeOffset.Parse(nowText, System.Globalization.CultureInfo.InvariantCulture);

        var delay = WarrantyReminderWorker.DelayUntilNextRun(now, EightAm, stockholm);

        var landsAtLocal = TimeZoneInfo.ConvertTime(now + delay, stockholm);

        Assert.Equal(new TimeSpan(8, 0, 0), landsAtLocal.TimeOfDay);
        Assert.InRange(delay, TimeSpan.Zero, TimeSpan.FromHours(25));
    }
}
