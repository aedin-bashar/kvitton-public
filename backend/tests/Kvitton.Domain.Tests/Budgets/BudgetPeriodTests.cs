using Kvitton.Domain.Budgets;

namespace Kvitton.Domain.Tests.Budgets;

public class BudgetPeriodTests
{
    [Fact]
    public void A_monthly_period_is_the_calendar_month_containing_the_day()
    {
        var period = BudgetPeriod.Containing(BudgetPeriodType.Monthly, new DateOnly(2026, 7, 16));

        Assert.Equal(new DateOnly(2026, 7, 1), period.Start);
        Assert.Equal(new DateOnly(2026, 8, 1), period.EndExclusive);
        Assert.Equal(31, period.Days);
    }

    [Fact]
    public void A_monthly_period_in_december_rolls_the_year()
    {
        var period = BudgetPeriod.Containing(BudgetPeriodType.Monthly, new DateOnly(2026, 12, 31));

        Assert.Equal(new DateOnly(2026, 12, 1), period.Start);
        Assert.Equal(new DateOnly(2027, 1, 1), period.EndExclusive);
    }

    [Fact]
    public void A_monthly_period_counts_februarys_own_days_not_a_fixed_span()
    {
        var common = BudgetPeriod.Containing(BudgetPeriodType.Monthly, new DateOnly(2026, 2, 15));
        var leap = BudgetPeriod.Containing(BudgetPeriodType.Monthly, new DateOnly(2024, 2, 10));

        Assert.Equal(28, common.Days);
        Assert.Equal(29, leap.Days);
    }

    [Theory]
    [InlineData(2026, 7, 13)]
    [InlineData(2026, 7, 15)]
    [InlineData(2026, 7, 19)]
    public void A_weekly_period_starts_on_monday_and_lasts_seven_days(int year, int month, int day)
    {
        var period = BudgetPeriod.Containing(BudgetPeriodType.Weekly, new DateOnly(year, month, day));

        Assert.Equal(DayOfWeek.Monday, period.Start.DayOfWeek);
        Assert.Equal(7, period.Days);
        Assert.True(period.Contains(new DateOnly(year, month, day)));
    }

    [Fact]
    public void A_weekly_period_may_straddle_a_month_boundary()
    {
        var period = BudgetPeriod.Containing(BudgetPeriodType.Weekly, new DateOnly(2026, 6, 30));

        Assert.Equal(new DateOnly(2026, 6, 29), period.Start);
        Assert.Equal(new DateOnly(2026, 7, 6), period.EndExclusive);
    }

    [Fact]
    public void Contains_is_half_open()
    {
        var period = BudgetPeriod.Containing(BudgetPeriodType.Monthly, new DateOnly(2026, 7, 16));

        Assert.True(period.Contains(period.Start));
        Assert.False(period.Contains(period.EndExclusive));
        Assert.False(period.Contains(period.Start.AddDays(-1)));
    }

    [Fact]
    public void An_undefined_period_type_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => BudgetPeriod.Containing((BudgetPeriodType)9, new DateOnly(2026, 7, 16)));
    }
}
