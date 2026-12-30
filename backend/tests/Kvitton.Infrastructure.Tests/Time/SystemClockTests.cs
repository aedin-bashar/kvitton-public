using Kvitton.Application.Common;
using Kvitton.Infrastructure.Time;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Time;

public class SystemClockTests
{
    [Fact]
    public void The_clock_answers_with_the_time_source_it_was_given()
    {
        var instant = new DateTimeOffset(2026, 8, 4, 9, 30, 0, TimeSpan.Zero);

        var clock = new SystemClock(new FakeTimeProvider(instant));

        Assert.Equal(instant, clock.UtcNow);
    }

    [Fact]
    public void The_clock_answers_at_offset_zero_whatever_the_machine_is_set_to()
    {
        var clock = new SystemClock(TimeProvider.System);

        Assert.Equal(TimeSpan.Zero, clock.UtcNow.Offset);
    }

    [Fact]
    public void The_clock_moves()
    {
        var source = new FakeTimeProvider(new DateTimeOffset(2026, 8, 4, 9, 30, 0, TimeSpan.Zero));

        var clock = new SystemClock(source);

        var before = clock.UtcNow;

        source.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(before.AddMinutes(5), clock.UtcNow);
    }

    [Fact]
    public void The_registration_supplies_a_clock_over_the_system_time()
    {
        var services = new ServiceCollection()
            .AddKvittonTime()
            .BuildServiceProvider();

        var clock = services.GetRequiredService<IClock>();

        Assert.IsType<SystemClock>(clock);

        Assert.Same(clock, services.GetRequiredService<IClock>());

        Assert.Same(TimeProvider.System, services.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void The_clock_refuses_to_be_built_without_a_time_source()
    {
        Assert.Throws<ArgumentNullException>(() => new SystemClock(null!));
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _now;

        public FakeTimeProvider(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now = _now.Add(by);
    }
}
