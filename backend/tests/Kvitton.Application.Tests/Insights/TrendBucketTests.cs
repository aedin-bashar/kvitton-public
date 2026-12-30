using Kvitton.Application.Insights;

namespace Kvitton.Application.Tests.Insights;

public class TrendBucketTests
{
    [Fact]
    public void A_month_runs_from_the_first_of_the_month_to_the_last()
    {
        var bucket = TrendBucket.Containing(TrendGranularity.Month, new DateOnly(2026, 7, 14));

        Assert.Equal(new DateOnly(2026, 7, 1), bucket.From);
        Assert.Equal(new DateOnly(2026, 7, 31), bucket.To);
        Assert.Equal("2026-07", bucket.Key);
    }

    [Fact]
    public void February_in_a_leap_year_is_twenty_nine_days_long()
    {
        var bucket = TrendBucket.Containing(TrendGranularity.Month, new DateOnly(2024, 2, 10));

        Assert.Equal(new DateOnly(2024, 2, 1), bucket.From);
        Assert.Equal(new DateOnly(2024, 2, 29), bucket.To);
        Assert.Equal("2024-02", bucket.Key);
    }

    [Fact]
    public void A_year_runs_from_the_first_of_January_to_the_last_of_December()
    {
        var bucket = TrendBucket.Containing(TrendGranularity.Year, new DateOnly(2026, 3, 5));

        Assert.Equal(new DateOnly(2026, 1, 1), bucket.From);
        Assert.Equal(new DateOnly(2026, 12, 31), bucket.To);
        Assert.Equal("2026", bucket.Key);
    }

    [Theory]
    [InlineData(2026, 7, 13)]
    [InlineData(2026, 7, 15)]
    [InlineData(2026, 7, 19)]
    public void A_week_runs_from_Monday_to_Sunday_whichever_day_of_it_is_asked_about(
        int year,
        int month,
        int day)
    {
        var bucket = TrendBucket.Containing(TrendGranularity.Week, new DateOnly(year, month, day));

        Assert.Equal(new DateOnly(2026, 7, 13), bucket.From);
        Assert.Equal(new DateOnly(2026, 7, 19), bucket.To);
        Assert.Equal(DayOfWeek.Monday, bucket.From.DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, bucket.To.DayOfWeek);
        Assert.Equal("2026-W29", bucket.Key);
    }

    [Fact]
    public void The_week_over_New_Year_is_keyed_to_the_year_the_ISO_calendar_gives_it()
    {
        var bucket = TrendBucket.Containing(TrendGranularity.Week, new DateOnly(2025, 12, 31));

        Assert.Equal(new DateOnly(2025, 12, 29), bucket.From);
        Assert.Equal(new DateOnly(2026, 1, 4), bucket.To);
        Assert.Equal("2026-W01", bucket.Key);
    }

    [Fact]
    public void Both_ends_of_a_bucket_are_inside_it_and_the_days_either_side_are_not()
    {
        var bucket = TrendBucket.Containing(TrendGranularity.Month, new DateOnly(2026, 7, 14));

        Assert.True(bucket.Contains(new DateOnly(2026, 7, 1)));
        Assert.True(bucket.Contains(new DateOnly(2026, 7, 31)));
        Assert.False(bucket.Contains(new DateOnly(2026, 6, 30)));
        Assert.False(bucket.Contains(new DateOnly(2026, 8, 1)));
    }

    [Fact]
    public void Stepping_a_month_back_crosses_a_year_boundary_without_counting_days()
    {
        var july = TrendBucket.Containing(TrendGranularity.Month, new DateOnly(2026, 7, 14));

        Assert.Equal("2026-06", july.Shift(-1).Key);
        Assert.Equal("2025-08", july.Shift(-11).Key);
        Assert.Equal("2025-07", july.Shift(-12).Key);
        Assert.Equal("2026-08", july.Shift(1).Key);
    }

    [Fact]
    public void Stepping_back_from_a_long_month_lands_on_the_whole_of_the_short_one()
    {
        var march = TrendBucket.Containing(TrendGranularity.Month, new DateOnly(2026, 3, 31));

        var february = march.Shift(-1);

        Assert.Equal(new DateOnly(2026, 2, 1), february.From);
        Assert.Equal(new DateOnly(2026, 2, 28), february.To);
    }

    [Fact]
    public void Stepping_a_week_moves_seven_days_and_stays_on_a_Monday()
    {
        var week = TrendBucket.Containing(TrendGranularity.Week, new DateOnly(2026, 7, 15));

        Assert.Equal(new DateOnly(2026, 7, 6), week.Shift(-1).From);
        Assert.Equal(new DateOnly(2026, 6, 22), week.Shift(-3).From);
        Assert.Equal(new DateOnly(2026, 7, 20), week.Shift(1).From);
    }

    [Fact]
    public void Stepping_a_year_moves_a_whole_year()
    {
        var year = TrendBucket.Containing(TrendGranularity.Year, new DateOnly(2026, 3, 5));

        Assert.Equal("2024", year.Shift(-2).Key);
        Assert.Equal(new DateOnly(2024, 1, 1), year.Shift(-2).From);
        Assert.Equal(new DateOnly(2024, 12, 31), year.Shift(-2).To);
    }

    [Theory]
    [InlineData(TrendGranularity.Week)]
    [InlineData(TrendGranularity.Month)]
    [InlineData(TrendGranularity.Year)]
    public void A_step_keeps_the_granularity_it_started_with(TrendGranularity granularity)
    {
        var bucket = TrendBucket.Containing(granularity, new DateOnly(2026, 7, 14));

        Assert.Equal(granularity, bucket.Shift(-5).Granularity);
    }

    [Fact]
    public void Stepping_nowhere_is_the_same_bucket()
    {
        var bucket = TrendBucket.Containing(TrendGranularity.Month, new DateOnly(2026, 7, 14));

        Assert.Equal(bucket, bucket.Shift(0));
    }

    [Fact]
    public void A_granularity_that_is_not_one_of_the_three_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TrendBucket.Containing((TrendGranularity)0, new DateOnly(2026, 7, 14)));
    }
}
