using Kvitton.Domain.Quotas;

namespace Kvitton.Domain.Tests.Quotas;

public class AnalysisQuotaPeriodTests
{
    private const string July = "2026-07";

    private static readonly DateTimeOffset OpenedAt = new(2026, 7, 1, 0, 15, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Later = OpenedAt.AddHours(3);

    private static AnalysisQuotaPeriod Open(int limitPages = 500) =>
        AnalysisQuotaPeriod.Open(Guid.NewGuid(), July, limitPages, OpenedAt);

    [Fact]
    public void A_new_period_has_its_whole_allowance_and_nothing_taken()
    {
        var period = Open();

        Assert.Equal(July, period.PeriodKey);
        Assert.Equal(500, period.LimitPages);
        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(0, period.CompletedPages);
        Assert.Equal(500, period.AvailablePages);
        Assert.False(period.ProviderReportedExhausted);
        Assert.Null(period.ProviderExhaustedAtUtc);
        Assert.Equal(OpenedAt, period.CreatedAtUtc);
        Assert.Equal(OpenedAt, period.UpdatedAtUtc);
    }

    [Fact]
    public void The_instants_a_period_records_are_in_utc_whatever_offset_it_was_handed()
    {
        var stockholm = new DateTimeOffset(2026, 7, 1, 2, 15, 0, TimeSpan.FromHours(2));

        var period = AnalysisQuotaPeriod.Open(Guid.NewGuid(), July, 500, stockholm);

        Assert.Equal(TimeSpan.Zero, period.CreatedAtUtc.Offset);
        Assert.Equal(stockholm, period.CreatedAtUtc);
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("July")]
    [InlineData("")]
    public void A_period_that_does_not_name_a_month_is_refused(string periodKey) =>
        Assert.Throws<ArgumentException>(
            () => AnalysisQuotaPeriod.Open(Guid.NewGuid(), periodKey, 500, OpenedAt));

    [Fact]
    public void A_period_without_an_id_is_refused() =>
        Assert.Throws<ArgumentException>(
            () => AnalysisQuotaPeriod.Open(Guid.Empty, July, 500, OpenedAt));

    [Fact]
    public void A_period_cannot_allow_a_negative_number_of_pages() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => AnalysisQuotaPeriod.Open(Guid.NewGuid(), July, -1, OpenedAt));

    [Fact]
    public void The_five_hundredth_page_is_available_and_the_five_hundred_and_first_is_not()
    {
        var period = Open();

        for (var page = 1; page <= 500; page++)
        {
            Assert.True(period.TryReserve(1, Later), $"Page {page} should have been available.");
        }

        Assert.Equal(500, period.ReservedPages);
        Assert.Equal(0, period.AvailablePages);
        Assert.False(period.TryReserve(1, Later));
        Assert.Equal(500, period.ReservedPages);
    }

    [Fact]
    public void Held_pages_and_spent_pages_count_against_the_same_ceiling()
    {
        var period = Open(limitPages: 3);

        Assert.True(period.TryReserve(1, Later));
        period.CompleteReservation(1, Later);
        Assert.True(period.TryReserve(1, Later));

        Assert.Equal(1, period.CompletedPages);
        Assert.Equal(1, period.ReservedPages);
        Assert.Equal(1, period.AvailablePages);

        Assert.True(period.TryReserve(1, Later));
        Assert.False(period.TryReserve(1, Later));
    }

    [Fact]
    public void A_reservation_larger_than_what_is_left_takes_nothing_at_all()
    {
        var period = Open(limitPages: 2);

        Assert.False(period.TryReserve(3, Later));
        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(2, period.AvailablePages);
    }

    [Fact]
    public void Being_refused_a_page_changes_nothing_about_the_period()
    {
        var period = Open(limitPages: 0);
        var before = period.UpdatedAtUtc;

        Assert.False(period.TryReserve(1, Later));

        Assert.Equal(before, period.UpdatedAtUtc);
    }

    [Fact]
    public void Completing_a_reservation_spends_the_page_it_was_holding()
    {
        var period = Open(limitPages: 10);
        period.TryReserve(1, OpenedAt);

        period.CompleteReservation(1, Later);

        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(1, period.CompletedPages);
        Assert.Equal(9, period.AvailablePages);
        Assert.Equal(Later, period.UpdatedAtUtc);
    }

    [Fact]
    public void Releasing_a_reservation_gives_the_page_back()
    {
        var period = Open(limitPages: 10);
        period.TryReserve(1, OpenedAt);

        period.ReleaseReservation(1, Later);

        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(0, period.CompletedPages);
        Assert.Equal(10, period.AvailablePages);
        Assert.Equal(Later, period.UpdatedAtUtc);
    }

    [Fact]
    public void Settling_pages_the_period_is_not_holding_is_refused_loudly()
    {
        var period = Open(limitPages: 10);
        period.TryReserve(1, OpenedAt);
        period.CompleteReservation(1, Later);

        Assert.Throws<QuotaLedgerException>(() => period.CompleteReservation(1, Later));
        Assert.Throws<QuotaLedgerException>(() => period.ReleaseReservation(1, Later));

        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(1, period.CompletedPages);
    }

    [Fact]
    public void Settling_more_pages_than_are_held_is_refused_before_anything_moves()
    {
        var period = Open(limitPages: 10);
        period.TryReserve(2, OpenedAt);

        Assert.Throws<QuotaLedgerException>(() => period.CompleteReservation(3, Later));

        Assert.Equal(2, period.ReservedPages);
        Assert.Equal(0, period.CompletedPages);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_reservation_is_for_at_least_one_page(int pages)
    {
        var period = Open();

        Assert.Throws<ArgumentOutOfRangeException>(() => period.TryReserve(pages, Later));
        Assert.Throws<ArgumentOutOfRangeException>(() => period.CompleteReservation(pages, Later));
        Assert.Throws<ArgumentOutOfRangeException>(() => period.ReleaseReservation(pages, Later));
    }

    [Fact]
    public void A_period_azure_has_declared_spent_gives_out_nothing_although_its_counters_show_pages()
    {
        var period = Open(limitPages: 500);

        period.RecordProviderExhaustion(Later);

        Assert.True(period.ProviderReportedExhausted);
        Assert.Equal(Later, period.ProviderExhaustedAtUtc);
        Assert.Equal(0, period.AvailablePages);
        Assert.False(period.TryReserve(1, Later));
        Assert.Equal(0, period.ReservedPages);
    }

    [Fact]
    public void The_instant_azure_first_refused_is_the_one_that_is_kept()
    {
        var period = Open();
        var second = Later.AddMinutes(5);

        period.RecordProviderExhaustion(Later);
        period.RecordProviderExhaustion(second);

        Assert.Equal(Later, period.ProviderExhaustedAtUtc);
        Assert.Equal(Later, period.UpdatedAtUtc);
    }

    [Fact]
    public void Pages_already_held_when_azure_refuses_can_still_be_settled()
    {
        var period = Open(limitPages: 10);
        period.TryReserve(1, OpenedAt);
        period.TryReserve(1, OpenedAt);

        period.RecordProviderExhaustion(Later);

        period.CompleteReservation(1, Later);
        period.ReleaseReservation(1, Later);

        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(1, period.CompletedPages);
    }
}
