using Kvitton.Application.Admin;
using Kvitton.Infrastructure.BackgroundProcessing;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

public class WorkerHeartbeatRegistryTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 17, 7, 0, 0, TimeSpan.Zero);

    [Fact]
    public void It_stamps_started_at_from_the_clock_when_it_is_constructed()
    {
        var registry = new WorkerHeartbeatRegistry(new StubClock(Start));

        Assert.Equal(Start, registry.StartedAtUtc);
    }

    [Fact]
    public void An_unrecorded_worker_is_absent_from_the_snapshot()
    {
        var registry = new WorkerHeartbeatRegistry(new StubClock(Start));

        Assert.Empty(registry.Snapshot());
    }

    [Fact]
    public void Recording_a_pass_keeps_the_worker_name_the_time_and_the_outcome()
    {
        var clock = new StubClock(Start);
        var registry = new WorkerHeartbeatRegistry(clock);

        clock.Set(Start.AddMinutes(3));
        registry.Record(WorkerNames.QuotaRenewal, succeeded: true);

        var beat = Assert.Single(registry.Snapshot());

        Assert.Equal(WorkerNames.QuotaRenewal, beat.Worker);
        Assert.Equal(Start.AddMinutes(3), beat.LastRunAtUtc);
        Assert.True(beat.LastRunSucceeded);
    }

    [Fact]
    public void A_later_pass_replaces_the_earlier_heartbeat_for_that_worker()
    {
        var clock = new StubClock(Start);
        var registry = new WorkerHeartbeatRegistry(clock);

        registry.Record(WorkerNames.ReceiptProcessing, succeeded: true);

        clock.Set(Start.AddSeconds(20));
        registry.Record(WorkerNames.ReceiptProcessing, succeeded: false);

        var beat = Assert.Single(registry.Snapshot());

        Assert.Equal(Start.AddSeconds(20), beat.LastRunAtUtc);
        Assert.False(beat.LastRunSucceeded);
    }

    [Fact]
    public void Each_worker_keeps_its_own_heartbeat()
    {
        var registry = new WorkerHeartbeatRegistry(new StubClock(Start));

        registry.Record(WorkerNames.ReceiptProcessing, succeeded: true);
        registry.Record(WorkerNames.MerchantGeocoding, succeeded: false);

        Assert.Equal(2, registry.Snapshot().Count);
    }

    private sealed class StubClock : TimeProvider
    {
        private DateTimeOffset _now;

        public StubClock(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Set(DateTimeOffset now) => _now = now;
    }
}
