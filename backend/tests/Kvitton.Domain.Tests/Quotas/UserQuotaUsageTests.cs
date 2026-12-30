using Kvitton.Domain.Quotas;

namespace Kvitton.Domain.Tests.Quotas;

public class UserQuotaUsageTests
{
    private const string July = "2026-07";

    private const int DefaultCap = 25;

    private static readonly DateTimeOffset OpenedAt = new(2026, 7, 3, 8, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Later = OpenedAt.AddDays(2);

    private static readonly Guid User = Guid.NewGuid();

    private static UserQuotaUsage Open() =>
        UserQuotaUsage.Open(Guid.NewGuid(), User, July, OpenedAt);

    [Fact]
    public void A_new_row_has_taken_nothing_and_uses_the_default_allowance()
    {
        var usage = Open();

        Assert.Equal(User, usage.UserId);
        Assert.Equal(July, usage.PeriodKey);
        Assert.Equal(0, usage.PagesUsed);
        Assert.Equal(0, usage.PagesReserved);
        Assert.Null(usage.CapOverride);
        Assert.Equal(0, usage.BonusPages);
        Assert.Equal(OpenedAt, usage.UpdatedAtUtc);
        Assert.Equal(DefaultCap, usage.EffectiveCap(DefaultCap));
    }

    [Fact]
    public void A_row_without_a_user_is_refused() =>
        Assert.Throws<ArgumentException>(
            () => UserQuotaUsage.Open(Guid.NewGuid(), Guid.Empty, July, OpenedAt));

    [Fact]
    public void A_row_that_does_not_name_a_month_is_refused() =>
        Assert.Throws<ArgumentException>(
            () => UserQuotaUsage.Open(Guid.NewGuid(), User, "2026-13", OpenedAt));

    [Fact]
    public void An_override_replaces_the_default_and_a_bonus_adds_to_whichever_applies()
    {
        var usage = Open();
        Assert.Equal(25, usage.EffectiveCap(DefaultCap));

        usage.GrantBonusPages(5, Later);
        Assert.Equal(30, usage.EffectiveCap(DefaultCap));

        usage.OverrideCap(100, Later);
        Assert.Equal(105, usage.EffectiveCap(DefaultCap));

        usage.OverrideCap(null, Later);
        Assert.Equal(30, usage.EffectiveCap(DefaultCap));
    }

    [Fact]
    public void Bonus_grants_accumulate()
    {
        var usage = Open();

        usage.GrantBonusPages(5, Later);
        usage.GrantBonusPages(5, Later);

        Assert.Equal(10, usage.BonusPages);
        Assert.Equal(35, usage.EffectiveCap(DefaultCap));
    }

    [Fact]
    public void An_override_of_zero_is_a_user_who_may_upload_nothing_and_is_not_the_default()
    {
        var usage = Open();

        usage.OverrideCap(0, Later);

        Assert.Equal(0, usage.EffectiveCap(DefaultCap));
        Assert.False(usage.TryReserve(1, DefaultCap, Later));
    }

    [Fact]
    public void The_last_page_of_the_cap_is_available_and_the_next_is_not()
    {
        var usage = Open();

        for (var page = 1; page <= DefaultCap; page++)
        {
            Assert.True(usage.TryReserve(1, DefaultCap, Later), $"Page {page} should have been available.");
        }

        Assert.False(usage.TryReserve(1, DefaultCap, Later));
        Assert.Equal(DefaultCap, usage.PagesReserved);
    }

    [Fact]
    public void Held_pages_and_spent_pages_count_against_the_same_cap()
    {
        var usage = Open();
        usage.OverrideCap(3, Later);

        Assert.True(usage.TryReserve(1, DefaultCap, Later));
        usage.CompleteReservation(1, Later);
        Assert.True(usage.TryReserve(1, DefaultCap, Later));
        Assert.True(usage.TryReserve(1, DefaultCap, Later));

        Assert.Equal(1, usage.PagesUsed);
        Assert.Equal(2, usage.PagesReserved);
        Assert.False(usage.TryReserve(1, DefaultCap, Later));
    }

    [Fact]
    public void What_is_available_is_what_the_cap_would_still_hand_out()
    {
        var usage = Open();
        usage.OverrideCap(3, Later);

        Assert.Equal(3, usage.AvailablePages(DefaultCap));

        Assert.True(usage.TryReserve(1, DefaultCap, Later));
        Assert.Equal(2, usage.AvailablePages(DefaultCap));

        usage.CompleteReservation(1, Later);
        Assert.Equal(2, usage.AvailablePages(DefaultCap));

        Assert.True(usage.TryReserve(2, DefaultCap, Later));
        Assert.Equal(0, usage.AvailablePages(DefaultCap));
        Assert.False(usage.TryReserve(1, DefaultCap, Later));
    }

    [Fact]
    public void What_is_available_follows_every_term_of_the_cap()
    {
        var usage = Open();

        Assert.Equal(DefaultCap, usage.AvailablePages(DefaultCap));
        Assert.Equal(DefaultCap + 10, usage.AvailablePages(DefaultCap + 10));

        usage.OverrideCap(5, Later);
        Assert.Equal(5, usage.AvailablePages(DefaultCap));

        usage.GrantBonusPages(2, Later);
        Assert.Equal(7, usage.AvailablePages(DefaultCap));
    }

    [Fact]
    public void What_is_available_is_never_negative()
    {
        var usage = Open();
        usage.TryReserve(5, DefaultCap, Later);
        usage.CompleteReservation(5, Later);

        usage.OverrideCap(2, Later);

        Assert.Equal(0, usage.AvailablePages(DefaultCap));
    }

    [Fact]
    public void Raising_the_default_for_everybody_gives_this_user_pages_without_touching_the_row()
    {
        var usage = Open();

        for (var page = 1; page <= DefaultCap; page++)
        {
            usage.TryReserve(1, DefaultCap, Later);
        }

        Assert.False(usage.TryReserve(1, DefaultCap, Later));
        Assert.True(usage.TryReserve(1, DefaultCap + 10, Later));
    }

    [Fact]
    public void A_cap_lowered_below_what_is_already_taken_leaves_no_pages_rather_than_a_debt()
    {
        var usage = Open();
        usage.TryReserve(5, DefaultCap, Later);
        usage.CompleteReservation(5, Later);

        usage.OverrideCap(2, Later);

        Assert.Equal(5, usage.PagesUsed);
        Assert.Equal(2, usage.EffectiveCap(DefaultCap));
        Assert.False(usage.TryReserve(1, DefaultCap, Later));

        usage.GrantBonusPages(1, Later);
        Assert.False(usage.TryReserve(1, DefaultCap, Later));
    }

    [Fact]
    public void Being_refused_a_page_changes_nothing_about_the_row()
    {
        var usage = Open();
        usage.OverrideCap(0, OpenedAt);
        var before = usage.UpdatedAtUtc;

        Assert.False(usage.TryReserve(1, DefaultCap, Later));

        Assert.Equal(before, usage.UpdatedAtUtc);
    }

    [Fact]
    public void Completing_a_reservation_charges_the_user_for_the_page_they_were_holding()
    {
        var usage = Open();
        usage.TryReserve(1, DefaultCap, OpenedAt);

        usage.CompleteReservation(1, Later);

        Assert.Equal(0, usage.PagesReserved);
        Assert.Equal(1, usage.PagesUsed);
        Assert.Equal(Later, usage.UpdatedAtUtc);
    }

    [Fact]
    public void Releasing_a_reservation_gives_the_page_back_to_the_user()
    {
        var usage = Open();
        usage.TryReserve(1, DefaultCap, OpenedAt);

        usage.ReleaseReservation(1, Later);

        Assert.Equal(0, usage.PagesReserved);
        Assert.Equal(0, usage.PagesUsed);
    }

    [Fact]
    public void Settling_pages_the_user_is_not_holding_is_refused_loudly()
    {
        var usage = Open();
        usage.TryReserve(1, DefaultCap, OpenedAt);
        usage.CompleteReservation(1, Later);

        Assert.Throws<QuotaLedgerException>(() => usage.CompleteReservation(1, Later));
        Assert.Throws<QuotaLedgerException>(() => usage.ReleaseReservation(1, Later));

        Assert.Equal(0, usage.PagesReserved);
        Assert.Equal(1, usage.PagesUsed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_reservation_is_for_at_least_one_page(int pages)
    {
        var usage = Open();

        Assert.Throws<ArgumentOutOfRangeException>(() => usage.TryReserve(pages, DefaultCap, Later));
        Assert.Throws<ArgumentOutOfRangeException>(() => usage.CompleteReservation(pages, Later));
        Assert.Throws<ArgumentOutOfRangeException>(() => usage.ReleaseReservation(pages, Later));
    }

    [Fact]
    public void Neither_allowance_can_be_negative()
    {
        var usage = Open();

        Assert.Throws<ArgumentOutOfRangeException>(() => usage.OverrideCap(-1, Later));
        Assert.Throws<ArgumentOutOfRangeException>(() => usage.GrantBonusPages(-1, Later));
        Assert.Throws<ArgumentOutOfRangeException>(() => usage.EffectiveCap(-1));
    }

    [Fact]
    public void The_instants_a_row_records_are_in_utc_whatever_offset_it_was_handed()
    {
        var stockholm = new DateTimeOffset(2026, 7, 3, 10, 0, 0, TimeSpan.FromHours(2));

        var usage = UserQuotaUsage.Open(Guid.NewGuid(), User, July, stockholm);

        Assert.Equal(TimeSpan.Zero, usage.UpdatedAtUtc.Offset);
        Assert.Equal(stockholm, usage.UpdatedAtUtc);
    }
}
