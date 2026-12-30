using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptItemValuesTests
{
    [Fact]
    public void A_line_needs_a_description_and_nothing_else()
    {
        var values = ReceiptItemValues.From("ARLA MELLANMJÖLK 1,5L");

        Assert.Equal("ARLA MELLANMJÖLK 1,5L", values.Description);
        Assert.Null(values.Quantity);
        Assert.Null(values.UnitPrice);
        Assert.Null(values.TotalPrice);
        Assert.Null(values.VatRate);
        Assert.Null(values.ProductCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Whitespace_is_not_a_description(string description) =>
        Assert.Throws<ArgumentException>(() => ReceiptItemValues.From(description));

    [Fact]
    public void A_description_is_trimmed_rather_than_refused_for_its_padding()
    {
        var values = ReceiptItemValues.From($"  {new string('x', ReceiptItemValues.MaxDescriptionLength)}  ");

        Assert.Equal(ReceiptItemValues.MaxDescriptionLength, values.Description.Length);
    }

    [Fact]
    public void A_description_longer_than_the_column_is_refused() =>
        Assert.Throws<ArgumentException>(() =>
            ReceiptItemValues.From(new string('x', ReceiptItemValues.MaxDescriptionLength + 1)));

    [Fact]
    public void An_article_number_longer_than_the_column_is_refused() =>
        Assert.Throws<ArgumentException>(() => ReceiptItemValues.From(
            "Batteri AA",
            productCode: new string('9', ReceiptItemValues.MaxProductCodeLength + 1)));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_article_number_is_no_article_number(string productCode)
    {
        var values = ReceiptItemValues.From("Batteri AA", productCode: productCode);

        Assert.Null(values.ProductCode);
    }

    [Fact]
    public void A_quantity_keeps_three_decimal_places_because_groceries_are_sold_by_weight()
    {
        var values = ReceiptItemValues.From("Tomater lösvikt", quantity: 0.482m);

        Assert.Equal(0.482m, values.Quantity);
    }

    [Fact]
    public void A_quantity_with_a_fourth_decimal_place_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ReceiptItemValues.From("Tomater lösvikt", quantity: 0.4825m));

    [Theory]
    [InlineData(12.345)]
    [InlineData(-0.001)]
    public void A_price_with_more_than_two_decimal_places_is_refused(double price)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ReceiptItemValues.From("Batteri AA", unitPrice: (decimal)price));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ReceiptItemValues.From("Batteri AA", totalPrice: (decimal)price));
    }

    [Fact]
    public void A_negative_total_is_a_discount_line_and_is_allowed()
    {
        var values = ReceiptItemValues.From("Rabatt", totalPrice: -10.00m);

        Assert.Equal(-10.00m, values.TotalPrice);
    }

    [Fact]
    public void A_vat_rate_is_a_percentage_and_not_a_fraction_of_one()
    {
        var values = ReceiptItemValues.From("Batteri AA", vatRate: 25.00m);

        Assert.Equal(25.00m, values.VatRate);
    }

    [Fact]
    public void A_negative_vat_rate_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ReceiptItemValues.From("Batteri AA", vatRate: -25.00m));

    [Fact]
    public void A_vat_rate_larger_than_the_column_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ReceiptItemValues.From("Batteri AA", vatRate: ReceiptItemValues.MaxVatRate + 0.01m));

    [Fact]
    public void Two_lines_that_say_the_same_thing_are_equal()
    {
        var one = ReceiptItemValues.From("Batteri AA", quantity: 2m, unitPrice: 24.90m);
        var other = ReceiptItemValues.From("Batteri AA", quantity: 2m, unitPrice: 24.90m);

        Assert.Equal(one, other);
    }

    [Fact]
    public void Two_lines_that_differ_in_one_number_are_not_equal()
    {
        var one = ReceiptItemValues.From("Batteri AA", quantity: 2m, unitPrice: 24.90m);
        var other = ReceiptItemValues.From("Batteri AA", quantity: 2m, unitPrice: 25.90m);

        Assert.NotEqual(one, other);
    }
}
