using Kvitton.Domain.Quotas;

namespace Kvitton.Domain.Tests.Quotas;

public class QuotaPeriodKeyTests
{
    [Theory]
    [InlineData("2026-07")]
    [InlineData("2026-01")]
    [InlineData("2026-12")]
    [InlineData("0001-01")]
    [InlineData("9999-12")]
    public void A_year_a_dash_and_a_month_is_a_key(string key) =>
        Assert.True(QuotaPeriodKey.IsValid(key));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-7")]
    [InlineData("2026-007")]
    [InlineData("2026/07")]
    [InlineData("2026 07")]
    [InlineData("26-07")]
    [InlineData("2026-00")]
    [InlineData("2026-13")]
    [InlineData("2026-99")]
    [InlineData("July 26")]
    [InlineData(" 026-07")]
    public void Anything_else_is_not(string? key) =>
        Assert.False(QuotaPeriodKey.IsValid(key));

    [Fact]
    public void Only_ascii_digits_count()
    {
        Assert.False(QuotaPeriodKey.IsValid("٢٠٢٦-٠٧"));
    }

    [Fact]
    public void Requiring_a_key_returns_it_unchanged()
    {
        Assert.Equal("2026-07", QuotaPeriodKey.Require("2026-07", "periodKey"));
    }

    [Fact]
    public void Requiring_a_malformed_key_names_the_parameter_and_shows_the_shape()
    {
        var thrown = Assert.Throws<ArgumentException>(
            () => QuotaPeriodKey.Require("2026-13", "periodKey"));

        Assert.Equal("periodKey", thrown.ParamName);
        Assert.Contains("YYYY-MM", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_is_as_long_as_the_column()
    {
        Assert.Equal(7, QuotaPeriodKey.Length);
        Assert.Equal(QuotaPeriodKey.Length, "2026-07".Length);
    }
}
