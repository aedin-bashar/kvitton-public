using System.Globalization;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class MoneyTests
{
    [Fact]
    public void An_amount_keeps_what_it_was_given()
    {
        var money = Money.From(129.50m, "SEK");

        Assert.Equal(129.50m, money.Amount);
        Assert.Equal("SEK", money.CurrencyCode);
    }

    [Theory]
    [InlineData("sek")]
    [InlineData("Sek")]
    [InlineData(" SEK ")]
    public void A_currency_code_is_upper_case_however_it_arrives(string currencyCode)
    {
        Assert.Equal("SEK", Money.From(1m, currencyCode).CurrencyCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("S")]
    [InlineData("SE")]
    [InlineData("SEKK")]
    [InlineData("752")]
    [InlineData("SE1")]
    [InlineData("SE ")]
    [InlineData("kr")]
    public void What_is_not_an_iso_code_is_not_a_currency(string currencyCode)
    {
        var failure = Assert.Throws<ArgumentException>(() => Money.From(1m, currencyCode));

        Assert.Equal("currencyCode", failure.ParamName);
    }

    [Fact]
    public void An_unknown_three_letter_code_is_accepted()
    {
        Assert.Equal("ZZZ", Money.From(1m, "ZZZ").CurrencyCode);
    }

    [Fact]
    public void More_precision_than_the_column_holds_is_refused()
    {
        var failure = Assert.Throws<ArgumentOutOfRangeException>(() => Money.From(1.005m, "SEK"));

        Assert.Equal("amount", failure.ParamName);
    }

    [Fact]
    public void Trailing_zeros_are_not_extra_precision()
    {
        Assert.Equal(12.5m, Money.From(12.500m, "SEK").Amount);
    }

    [Fact]
    public void An_amount_larger_than_the_column_holds_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Money.From(10_000_000_000_000_000.00m, "SEK"));
    }

    [Fact]
    public void The_largest_storable_amount_is_accepted()
    {
        Assert.Equal(9_999_999_999_999_999.99m, Money.From(9_999_999_999_999_999.99m, "SEK").Amount);
    }

    [Fact]
    public void A_negative_amount_is_ordinary()
    {
        Assert.Equal(-10m, Money.From(-10m, "SEK").Amount);
    }

    [Fact]
    public void Zero_is_still_denominated()
    {
        Assert.Equal(Money.From(0m, "SEK"), Money.Zero("sek"));
    }

    [Fact]
    public void The_same_amount_in_the_same_currency_is_the_same_value()
    {
        Assert.Equal(Money.From(99m, "SEK"), Money.From(99m, "SEK"));
        Assert.Equal(Money.From(99m, "SEK").GetHashCode(), Money.From(99m, "SEK").GetHashCode());
    }

    [Fact]
    public void Written_differently_is_still_the_same_amount()
    {
        Assert.Equal(Money.From(12.50m, "SEK"), Money.From(12.5m, "SEK"));
        Assert.Equal(Money.From(12.50m, "SEK").GetHashCode(), Money.From(12.5m, "SEK").GetHashCode());
    }

    [Fact]
    public void The_same_number_in_another_currency_is_another_value()
    {
        Assert.NotEqual(Money.From(99m, "SEK"), Money.From(99m, "EUR"));
    }

    [Fact]
    public void Amounts_in_one_currency_add_up()
    {
        Assert.Equal(Money.From(125m, "SEK"), Money.From(100m, "SEK") + Money.From(25m, "SEK"));
        Assert.Equal(Money.From(125m, "SEK"), Money.From(100m, "SEK").Add(Money.From(25m, "SEK")));
    }

    [Fact]
    public void Amounts_in_one_currency_subtract()
    {
        Assert.Equal(Money.From(-0.01m, "SEK"), Money.From(99.99m, "SEK") - Money.From(100m, "SEK"));
        Assert.Equal(Money.From(-0.01m, "SEK"), Money.From(99.99m, "SEK").Subtract(Money.From(100m, "SEK")));
    }

    [Fact]
    public void An_amount_can_be_flipped()
    {
        Assert.Equal(Money.From(-49.90m, "SEK"), -Money.From(49.90m, "SEK"));
    }

    [Fact]
    public void Two_currencies_never_become_one()
    {
        var failure = Assert.Throws<CurrencyMismatchException>(
            () => Money.From(100m, "SEK") + Money.From(10m, "EUR"));

        Assert.Equal("SEK", failure.LeftCurrencyCode);
        Assert.Equal("EUR", failure.RightCurrencyCode);
        Assert.Contains("SEK", failure.Message, StringComparison.Ordinal);
        Assert.Contains("EUR", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Subtracting_across_currencies_is_refused_too()
    {
        Assert.Throws<CurrencyMismatchException>(() => Money.From(100m, "SEK") - Money.From(10m, "NOK"));
    }

    [Fact]
    public void An_amount_reads_the_same_in_every_culture()
    {
        var original = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");

            Assert.Equal("1234.50 SEK", Money.From(1234.50m, "SEK").ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
