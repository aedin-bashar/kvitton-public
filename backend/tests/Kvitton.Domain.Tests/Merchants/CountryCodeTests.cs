using Kvitton.Domain.Merchants;

namespace Kvitton.Domain.Tests.Merchants;

public class CountryCodeTests
{
    [Fact]
    public void The_code_every_captured_reading_carries_becomes_the_one_the_column_holds()
    {
        Assert.Equal("SE", CountryCode.From("SWE").Value);
    }

    [Theory]
    [InlineData("NOR", "NO")]
    [InlineData("DNK", "DK")]
    [InlineData("FIN", "FI")]
    [InlineData("DEU", "DE")]
    [InlineData("USA", "US")]
    [InlineData("GBR", "GB")]
    public void Any_alpha_three_this_runtime_knows_converts(string alpha3, string alpha2)
    {
        Assert.Equal(alpha2, CountryCode.From(alpha3).Value);
    }

    [Theory]
    [InlineData("SE", "SE")]
    [InlineData("se", "SE")]
    [InlineData("  se  ", "SE")]
    [InlineData("sWe", "SE")]
    public void A_code_is_upper_cased_and_trimmed_whichever_notation_it_arrived_in(
        string given,
        string expected)
    {
        Assert.Equal(expected, CountryCode.From(given).Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("S")]
    [InlineData("SVER")]
    [InlineData("S E")]
    [InlineData("S-E")]
    [InlineData("46")]
    public void Anything_that_is_not_a_country_code_is_no_code_rather_than_a_guess(string? given)
    {
        Assert.False(CountryCode.TryFrom(given, out var code));
        Assert.Null(code);
    }

    [Fact]
    public void An_unknown_three_letter_code_is_dropped_and_not_shortened()
    {
        Assert.False(CountryCode.TryFrom("XXX", out _));
    }

    [Fact]
    public void The_strict_form_throws_on_what_the_lenient_one_refuses()
    {
        Assert.Throws<ArgumentException>(() => CountryCode.From("SVER"));
    }

    [Fact]
    public void Two_codes_with_the_same_value_are_the_same_code()
    {
        Assert.Equal(CountryCode.From("SWE"), CountryCode.From("se"));
    }

    [Fact]
    public void It_reads_as_the_two_letters()
    {
        Assert.Equal("SE", CountryCode.From("SWE").ToString());
    }
}
