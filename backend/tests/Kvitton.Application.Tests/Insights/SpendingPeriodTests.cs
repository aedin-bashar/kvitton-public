using System.Globalization;
using Kvitton.Application.Insights;

namespace Kvitton.Application.Tests.Insights;

public class SpendingPeriodTests
{
    [Fact]
    public void A_period_spans_both_of_its_ends()
    {
        var period = new SpendingPeriod(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));

        Assert.Equal(31, period.LengthInDays);
    }

    [Fact]
    public void A_single_day_is_one_day_long()
    {
        var day = new DateOnly(2026, 7, 14);

        Assert.Equal(1, new SpendingPeriod(day, day).LengthInDays);
    }

    [Fact]
    public void A_period_that_ends_before_it_starts_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SpendingPeriod(new DateOnly(2026, 7, 31), new DateOnly(2026, 7, 1)));
    }

    [Fact]
    public void The_month_of_a_day_runs_from_its_first_to_its_last()
    {
        var period = SpendingPeriod.MonthOf(new DateOnly(2026, 2, 14));

        Assert.Equal(new DateOnly(2026, 2, 1), period.From);
        Assert.Equal(new DateOnly(2026, 2, 28), period.To);
    }

    [Fact]
    public void The_month_of_a_day_in_a_leap_february_ends_on_the_twenty_ninth()
    {
        var period = SpendingPeriod.MonthOf(new DateOnly(2028, 2, 3));

        Assert.Equal(new DateOnly(2028, 2, 29), period.To);
    }

    [Fact]
    public void A_whole_calendar_month_is_compared_with_the_calendar_month_before_it()
    {
        var july = new SpendingPeriod(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));

        var previous = july.Previous();

        Assert.Equal(new DateOnly(2026, 6, 1), previous.From);
        Assert.Equal(new DateOnly(2026, 6, 30), previous.To);
    }

    [Fact]
    public void March_is_compared_with_february_although_february_is_shorter()
    {
        var march = new SpendingPeriod(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        var previous = march.Previous();

        Assert.Equal(new DateOnly(2026, 2, 1), previous.From);
        Assert.Equal(new DateOnly(2026, 2, 28), previous.To);
        Assert.Equal(28, previous.LengthInDays);
    }

    [Fact]
    public void January_is_compared_with_december_of_the_year_before()
    {
        var january = new SpendingPeriod(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));

        var previous = january.Previous();

        Assert.Equal(new DateOnly(2025, 12, 1), previous.From);
        Assert.Equal(new DateOnly(2025, 12, 31), previous.To);
    }

    [Fact]
    public void A_whole_calendar_year_is_compared_with_the_year_before_it()
    {
        var year = new SpendingPeriod(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        var previous = year.Previous();

        Assert.Equal(new DateOnly(2025, 1, 1), previous.From);
        Assert.Equal(new DateOnly(2025, 12, 31), previous.To);
    }

    [Fact]
    public void A_week_is_compared_with_the_seven_days_before_it()
    {
        var week = new SpendingPeriod(new DateOnly(2026, 7, 13), new DateOnly(2026, 7, 19));

        var previous = week.Previous();

        Assert.Equal(new DateOnly(2026, 7, 6), previous.From);
        Assert.Equal(new DateOnly(2026, 7, 12), previous.To);
    }

    [Fact]
    public void A_single_day_is_compared_with_the_day_before()
    {
        var day = new SpendingPeriod(new DateOnly(2026, 7, 14), new DateOnly(2026, 7, 14));

        var previous = day.Previous();

        Assert.Equal(new DateOnly(2026, 7, 13), previous.From);
        Assert.Equal(new DateOnly(2026, 7, 13), previous.To);
    }

    [Fact]
    public void A_partial_month_keeps_its_length_rather_than_becoming_the_month_before()
    {
        var period = new SpendingPeriod(new DateOnly(2026, 7, 2), new DateOnly(2026, 7, 20));

        var previous = period.Previous();

        Assert.Equal(new DateOnly(2026, 6, 13), previous.From);
        Assert.Equal(new DateOnly(2026, 7, 1), previous.To);
        Assert.Equal(period.LengthInDays, previous.LengthInDays);
    }

    [Theory]
    [InlineData("2026-07-01", "2026-07-31")]
    [InlineData("2026-01-01", "2026-12-31")]
    [InlineData("2026-07-13", "2026-07-19")]
    [InlineData("2026-02-01", "2026-02-28")]
    public void The_comparison_period_always_ends_the_day_before_this_one_starts(string from, string to)
    {
        var period = new SpendingPeriod(Iso(from), Iso(to));

        Assert.Equal(period.From.AddDays(-1), period.Previous().To);
    }

    private static DateOnly Iso(string value) =>
        DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    [Fact]
    public void A_range_longer_than_the_calendar_behind_it_is_clamped_rather_than_thrown()
    {
        var period = new SpendingPeriod(DateOnly.MinValue.AddDays(1), new DateOnly(2026, 7, 31));

        var previous = period.Previous();

        Assert.Equal(DateOnly.MinValue, previous.From);
        Assert.Equal(DateOnly.MinValue, previous.To);
    }
}
