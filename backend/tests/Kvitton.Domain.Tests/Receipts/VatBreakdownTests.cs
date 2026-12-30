using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class VatBreakdownTests
{
    [Fact]
    public void A_line_keeps_its_rate_amount_and_confidence()
    {
        var line = VatBreakdown.From(6.00m, 3.03m, 0.965m);

        Assert.Equal(6.00m, line.Rate);
        Assert.Equal(3.03m, line.Amount);
        Assert.Equal(0.965m, line.Confidence);
    }

    [Fact]
    public void A_line_may_carry_an_amount_with_no_rate()
    {
        var line = VatBreakdown.From(null, 12.50m, null);

        Assert.Null(line.Rate);
        Assert.Equal(12.50m, line.Amount);
    }

    [Fact]
    public void A_negative_amount_is_allowed_because_a_return_line_carries_negative_vat()
    {
        var line = VatBreakdown.From(25.00m, -4.00m, null);

        Assert.Equal(-4.00m, line.Amount);
    }

    [Fact]
    public void Two_lines_with_the_same_facts_are_equal()
    {
        Assert.Equal(
            VatBreakdown.From(12.00m, 13.82m, 0.96m),
            VatBreakdown.From(12.00m, 13.82m, 0.96m));
    }

    [Theory]
    [InlineData(-1.00)]
    [InlineData(1000.00)]
    [InlineData(6.005)]
    public void A_rate_that_the_schema_cannot_store_is_refused(double rate) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => VatBreakdown.From((decimal)rate, 3.03m, null));

    [Fact]
    public void An_amount_with_more_than_two_decimal_places_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => VatBreakdown.From(6.00m, 3.031m, null));

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    public void A_confidence_outside_zero_to_one_is_refused(double confidence) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => VatBreakdown.From(6.00m, 3.03m, (decimal)confidence));
}
