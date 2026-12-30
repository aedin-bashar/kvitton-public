using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Quotas;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Quotas;

public class QuotaReservationAttemptTests
{
    private const string July = "2026-07";

    private static readonly DateTimeOffset Now = new(2026, 7, 15, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid User = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public void A_page_within_both_ceilings_is_taken_from_both()
    {
        var period = Period(limit: 500);
        var usage = Usage();
        var reservationId = Guid.NewGuid();

        var decision = Decide(period, usage, reservationId: reservationId);

        Assert.Equal(QuotaReservationOutcome.Reserved, decision.Result.Outcome);
        Assert.Equal(reservationId, decision.Result.ReservationId);
        Assert.Equal(July, decision.Result.PeriodKey);

        Assert.Equal(1, period.ReservedPages);
        Assert.Equal(1, usage.PagesReserved);
    }

    [Fact]
    public void Without_enforced_limits_a_user_past_both_ceilings_still_gets_a_page()
    {
        var period = Period(limit: 500, completed: 500);
        var usage = Usage(used: 25);

        var decision = QuotaReservationAttempt.Decide(
            period,
            usage,
            ReceiptId.New(),
            User,
            1,
            25,
            Guid.NewGuid(),
            Now,
            enforceLimits: false);

        Assert.Equal(QuotaReservationOutcome.Reserved, decision.Result.Outcome);
        Assert.NotNull(decision.Reservation);
        Assert.Equal(1, period.ReservedPages);
        Assert.Equal(1, usage.PagesReserved);
    }

    [Fact]
    public void The_row_written_describes_the_page_the_counters_moved()
    {
        var receipt = ReceiptId.New();
        var reservationId = Guid.NewGuid();

        var decision = Decide(Period(500), Usage(), receipt, reservationId, pages: 1);

        var reservation = Assert.IsType<AnalysisQuotaReservation>(decision.Reservation);

        Assert.Equal(reservationId, reservation.Id);
        Assert.Equal(receipt, reservation.ReceiptId);
        Assert.Equal(User, reservation.UserId);
        Assert.Equal(July, reservation.PeriodKey);
        Assert.Equal(1, reservation.PageCount);
        Assert.Equal(QuotaReservationStatus.Reserved, reservation.Status);
        Assert.True(reservation.IsOutstanding);
    }

    [Fact]
    public void The_last_page_of_the_month_is_taken_and_the_next_one_is_refused()
    {
        var period = Period(limit: 500, completed: 499);
        var usage = Usage();

        Assert.Equal(QuotaReservationOutcome.Reserved, Decide(period, usage).Result.Outcome);
        Assert.Equal(500, period.CompletedPages + period.ReservedPages);

        var refused = Decide(period, Usage());

        Assert.Equal(QuotaReservationOutcome.GlobalQuotaExhausted, refused.Result.Outcome);
        Assert.Null(refused.Reservation);
    }

    [Fact]
    public void A_month_the_provider_has_declared_spent_gives_out_nothing()
    {
        var period = Period(limit: 500);
        period.RecordProviderExhaustion(Now);

        var decision = Decide(period, Usage());

        Assert.Equal(QuotaReservationOutcome.GlobalQuotaExhausted, decision.Result.Outcome);
        Assert.Null(decision.Reservation);
    }

    [Fact]
    public void A_user_at_their_cap_is_refused_although_the_month_has_pages()
    {
        var period = Period(limit: 500);
        var usage = Usage(used: 25);

        var decision = Decide(period, usage, defaultUserMonthlyPages: 25);

        Assert.Equal(QuotaReservationOutcome.UserCapReached, decision.Result.Outcome);
        Assert.Null(decision.Reservation);
    }

    [Fact]
    public void A_per_user_refusal_leaves_the_global_counter_moved_on_the_object()
    {
        var period = Period(limit: 500);

        var decision = Decide(period, Usage(used: 25), defaultUserMonthlyPages: 25);

        Assert.Equal(QuotaReservationOutcome.UserCapReached, decision.Result.Outcome);
        Assert.Equal(1, period.ReservedPages);
    }

    [Fact]
    public void The_global_ceiling_is_the_refusal_a_caller_refused_by_both_hears()
    {
        var decision = Decide(
            Period(limit: 500, completed: 500),
            Usage(used: 25),
            defaultUserMonthlyPages: 25);

        Assert.Equal(QuotaReservationOutcome.GlobalQuotaExhausted, decision.Result.Outcome);
    }

    [Theory]
    [InlineData(25, null, 0, 25, false)]
    [InlineData(25, null, 5, 25, true)]
    [InlineData(25, 40, 0, 25, true)]
    [InlineData(40, 40, 0, 25, false)]
    [InlineData(40, 40, 1, 25, true)]
    [InlineData(0, 0, 0, 25, false)]
    public void The_effective_cap_is_the_override_the_default_and_the_bonus(
        int used,
        int? capOverride,
        int bonus,
        int defaultMonthlyPages,
        bool expectReserved)
    {
        var usage = Usage(used: used);

        if (capOverride is not null)
        {
            usage.OverrideCap(capOverride, Now);
        }

        if (bonus > 0)
        {
            usage.GrantBonusPages(bonus, Now);
        }

        var decision = Decide(Period(500), usage, defaultUserMonthlyPages: defaultMonthlyPages);

        Assert.Equal(expectReserved, decision.Result.IsReserved);
    }

    [Fact]
    public void A_period_and_a_usage_row_from_different_months_are_refused_outright()
    {
        var exception = Assert.Throws<ArgumentException>(
            () => Decide(Period(500), Usage(periodKey: "2026-08")));

        Assert.Contains("2026-07", exception.Message, StringComparison.Ordinal);
        Assert.Contains("2026-08", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_lost_row_version_comparison_is_worth_retrying() =>
        Assert.True(QuotaReservationAttempt.IsContention(new DbUpdateConcurrencyException()));

    [Fact]
    public void Anything_else_is_not_retried()
    {
        Exception[] failures =
        [
            new InvalidOperationException("no connection"),
            new OperationCanceledException(),
            new TimeoutException(),

            new DbUpdateException("write failed", new InvalidOperationException()),
        ];

        foreach (var failure in failures)
        {
            Assert.False(QuotaReservationAttempt.IsContention(failure), failure.GetType().Name);
        }
    }

    private static AnalysisQuotaPeriod Period(int limit, int completed = 0)
    {
        var period = AnalysisQuotaPeriod.Open(Guid.NewGuid(), July, limit, Now);

        for (var page = 0; page < completed; page++)
        {
            Assert.True(period.TryReserve(1, Now));
            period.CompleteReservation(1, Now);
        }

        return period;
    }

    private static UserQuotaUsage Usage(int used = 0, string periodKey = July)
    {
        var usage = UserQuotaUsage.Open(Guid.NewGuid(), User, periodKey, Now);

        for (var page = 0; page < used; page++)
        {
            Assert.True(usage.TryReserve(1, int.MaxValue, Now));
            usage.CompleteReservation(1, Now);
        }

        return usage;
    }

    private static QuotaReservationDecision Decide(
        AnalysisQuotaPeriod period,
        UserQuotaUsage usage,
        ReceiptId? receiptId = null,
        Guid? reservationId = null,
        int pages = 1,
        int defaultUserMonthlyPages = 25) =>
        QuotaReservationAttempt.Decide(
            period,
            usage,
            receiptId ?? ReceiptId.New(),
            User,
            pages,
            defaultUserMonthlyPages,
            reservationId ?? Guid.NewGuid(),
            Now);
}
