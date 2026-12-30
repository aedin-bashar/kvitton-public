using System.Globalization;
using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;

namespace Kvitton.Application.Tests.Quotas;

public class CalendarMonthQuotaPeriodCalculatorTests
{
    private readonly IQuotaPeriodCalculator _calculator = new CalendarMonthQuotaPeriodCalculator();

    [Theory]
    [InlineData("2026-07-15T12:00:00Z", "2026-07")]
    [InlineData("2026-07-01T00:00:00Z", "2026-07")]
    [InlineData("2026-07-31T23:59:59Z", "2026-07")]
    [InlineData("2026-01-01T00:00:00Z", "2026-01")]
    [InlineData("2026-09-30T23:59:59Z", "2026-09")]
    [InlineData("2026-12-31T23:59:59Z", "2026-12")]
    public void An_instant_names_the_month_it_falls_in(string instant, string expected) =>
        Assert.Equal(expected, _calculator.PeriodKeyAt(Instant(instant)));

    [Theory]
    [InlineData("2026-08-01T00:30:00+02:00", "2026-07")]
    [InlineData("2026-07-31T20:30:00-04:00", "2026-08")]
    public void The_month_is_the_month_in_utc(string instant, string expected) =>
        Assert.Equal(expected, _calculator.PeriodKeyAt(Instant(instant)));

    [Fact]
    public void Every_key_it_produces_is_one_the_ledger_accepts()
    {
        var instant = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        for (var month = 0; month < 24; month++)
        {
            Assert.True(QuotaPeriodKey.IsValid(_calculator.PeriodKeyAt(instant.AddMonths(month))));
        }
    }

    [Fact]
    public void The_key_does_not_depend_on_the_ambient_culture()
    {
        var original = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");

            Assert.Equal("2026-07", _calculator.PeriodKeyAt(Instant("2026-07-15T12:00:00Z")));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("2026-07", "2026-07-01T00:00:00Z")]
    [InlineData("2026-01", "2026-01-01T00:00:00Z")]
    [InlineData("2026-12", "2026-12-01T00:00:00Z")]
    public void A_period_starts_at_midnight_utc_on_the_first(string key, string expected) =>
        Assert.Equal(Instant(expected), _calculator.PeriodStartUtc(key));

    [Theory]
    [InlineData("2026-07", "2026-08-01T00:00:00Z")]
    [InlineData("2026-12", "2027-01-01T00:00:00Z")]
    [InlineData("2028-01", "2028-02-01T00:00:00Z")]
    [InlineData("2028-02", "2028-03-01T00:00:00Z")]
    public void A_period_ends_where_the_next_one_starts(string key, string expected) =>
        Assert.Equal(Instant(expected), _calculator.PeriodEndUtc(key));

    [Theory]
    [InlineData("2026-07")]
    [InlineData("2026-02")]
    [InlineData("2028-02")]
    [InlineData("2026-12")]
    public void The_range_a_key_names_is_exactly_the_instants_that_name_it_back(string key)
    {
        var start = _calculator.PeriodStartUtc(key);
        var end = _calculator.PeriodEndUtc(key);

        Assert.Equal(key, _calculator.PeriodKeyAt(start));
        Assert.Equal(key, _calculator.PeriodKeyAt(end.AddTicks(-1)));
        Assert.NotEqual(key, _calculator.PeriodKeyAt(start.AddTicks(-1)));
        Assert.NotEqual(key, _calculator.PeriodKeyAt(end));
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("2026-7")]
    [InlineData("July 26")]
    public void A_malformed_key_is_refused_by_the_type_that_owns_the_shape(string key)
    {
        var thrown = Assert.Throws<ArgumentException>(() => _calculator.PeriodStartUtc(key));

        Assert.Equal("periodKey", thrown.ParamName);
        Assert.Contains("YYYY-MM", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Year_zero_is_a_well_formed_key_and_still_not_a_month()
    {
        Assert.True(QuotaPeriodKey.IsValid("0000-01"));

        var thrown = Assert.Throws<ArgumentException>(() => _calculator.PeriodStartUtc("0000-01"));

        Assert.Equal("periodKey", thrown.ParamName);
        Assert.Contains("year zero", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_last_representable_month_has_a_start_but_no_end()
    {
        Assert.Equal(
            new DateTimeOffset(9999, 12, 1, 0, 0, 0, TimeSpan.Zero),
            _calculator.PeriodStartUtc("9999-12"));

        var thrown = Assert.Throws<ArgumentException>(() => _calculator.PeriodEndUtc("9999-12"));

        Assert.Equal("periodKey", thrown.ParamName);
        Assert.Contains("9999-12", thrown.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2026-07-15T12:00:00Z", "2026-08-01T00:15:00Z")]
    [InlineData("2026-07-01T00:15:00Z", "2026-08-01T00:15:00Z")]
    [InlineData("2026-07-31T23:59:59Z", "2026-08-01T00:15:00Z")]
    [InlineData("2026-12-20T09:00:00Z", "2027-01-01T00:15:00Z")]
    [InlineData("2028-01-31T23:00:00Z", "2028-02-01T00:15:00Z")]
    [InlineData("2028-02-29T23:00:00Z", "2028-03-01T00:15:00Z")]
    public void The_next_allowance_arrives_at_a_quarter_past_midnight_on_the_first(
        string instant,
        string expected) =>
        Assert.Equal(Instant(expected), _calculator.NextRenewalAtUtc(Instant(instant)));

    [Theory]
    [InlineData("2026-08-01T00:00:00Z", "2026-08-01T00:15:00Z")]
    [InlineData("2026-08-01T00:05:00Z", "2026-08-01T00:15:00Z")]
    [InlineData("2026-08-01T00:14:59Z", "2026-08-01T00:15:00Z")]
    public void Inside_the_cushion_the_answer_is_later_the_same_day(
        string instant,
        string expected) =>
        Assert.Equal(Instant(expected), _calculator.NextRenewalAtUtc(Instant(instant)));

    [Theory]
    [InlineData("2026-07-15T12:00:00Z")]
    [InlineData("2026-08-01T00:15:00Z")]
    [InlineData("2026-08-01T00:00:00Z")]
    public void The_next_renewal_is_strictly_after_the_instant_given(string instant)
    {
        var now = Instant(instant);

        Assert.True(_calculator.NextRenewalAtUtc(now) > now);
    }

    [Fact]
    public void The_renewal_is_computed_from_the_month_in_utc()
    {
        var stockholmMidnight = new DateTimeOffset(2026, 8, 1, 0, 30, 0, TimeSpan.FromHours(2));

        var renewal = _calculator.NextRenewalAtUtc(stockholmMidnight);

        Assert.Equal(Instant("2026-08-01T00:15:00Z"), renewal);
        Assert.Equal(TimeSpan.Zero, renewal.Offset);
    }

    [Fact]
    public void The_renewal_and_the_period_boundary_are_the_same_arithmetic()
    {
        var instant = new DateTimeOffset(2026, 1, 10, 13, 45, 0, TimeSpan.Zero);

        for (var month = 0; month < 24; month++)
        {
            var now = instant.AddMonths(month);
            var thisPeriod = _calculator.PeriodKeyAt(now);

            Assert.Equal(
                _calculator.PeriodEndUtc(thisPeriod).AddMinutes(15),
                _calculator.NextRenewalAtUtc(now));
        }
    }

    [Fact]
    public void There_is_no_renewal_after_the_last_representable_month()
    {
        var thrown = Assert.Throws<ArgumentOutOfRangeException>(
            () => _calculator.NextRenewalAtUtc(new DateTimeOffset(9999, 12, 31, 12, 0, 0, TimeSpan.Zero)));

        Assert.Equal("instant", thrown.ParamName);
    }

    private static DateTimeOffset Instant(string instant) =>
        DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture, DateTimeStyles.None);
}
