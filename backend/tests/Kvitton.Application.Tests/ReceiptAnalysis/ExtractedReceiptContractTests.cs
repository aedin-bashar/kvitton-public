using System.Reflection;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Tests.ReceiptAnalysis;

public class ExtractedReceiptContractTests
{
    [Theory]
    [InlineData("MerchantName", nameof(ExtractedReceipt.Merchant), typeof(ExtractedField<MerchantName>))]
    [InlineData("MerchantAddress", nameof(ExtractedReceipt.MerchantAddress), typeof(ExtractedMerchantAddress))]
    [InlineData("MerchantPhoneNumber", nameof(ExtractedReceipt.MerchantPhoneNumber), typeof(ExtractedField<string>))]
    [InlineData("TransactionDate", nameof(ExtractedReceipt.TransactionDate), typeof(ExtractedField<DateOnly>))]
    [InlineData("TransactionTime", nameof(ExtractedReceipt.TransactionTime), typeof(ExtractedField<TimeOnly>))]
    [InlineData("Subtotal", nameof(ExtractedReceipt.Subtotal), typeof(ExtractedField<Money>))]
    [InlineData("TotalTax", nameof(ExtractedReceipt.TotalTax), typeof(ExtractedField<Money>))]
    [InlineData("Tip", nameof(ExtractedReceipt.Tip), typeof(ExtractedField<Money>))]
    [InlineData("Total", nameof(ExtractedReceipt.Total), typeof(ExtractedField<Money>))]
    public void Every_scalar_field_spec_11_2_consumes_lands_on_the_receipt(
        string azureField,
        string member,
        Type expected) =>
        AssertReceives<ExtractedReceipt>(azureField, member, expected, nullable: true);

    [Theory]
    [InlineData("TaxDetails[]", nameof(ExtractedReceipt.TaxDetails), typeof(IReadOnlyList<ExtractedVatDetail>))]
    [InlineData("Items[]", nameof(ExtractedReceipt.Items), typeof(IReadOnlyList<ExtractedLineItem>))]
    public void Every_collection_spec_11_2_consumes_lands_on_the_receipt(
        string azureField,
        string member,
        Type expected) =>
        AssertReceives<ExtractedReceipt>(azureField, member, expected, nullable: false);

    [Theory]
    [InlineData("MerchantAddress", nameof(ExtractedMerchantAddress.StreetAddress), typeof(string))]
    [InlineData("MerchantAddress", nameof(ExtractedMerchantAddress.PostalCode), typeof(string))]
    [InlineData("MerchantAddress", nameof(ExtractedMerchantAddress.City), typeof(string))]
    [InlineData("CountryRegion", nameof(ExtractedMerchantAddress.CountryCode), typeof(string))]
    public void The_address_spec_11_2_consumes_is_split_the_way_the_merchant_row_is(
        string azureField,
        string member,
        Type expected) =>
        AssertReceives<ExtractedMerchantAddress>(azureField, member, expected, nullable: true);

    [Theory]
    [InlineData("Items[].Description", nameof(ExtractedLineItem.Description), typeof(string), false)]
    [InlineData("Items[].Quantity", nameof(ExtractedLineItem.Quantity), typeof(decimal), true)]
    [InlineData("Items[].Price", nameof(ExtractedLineItem.UnitPrice), typeof(Money), true)]
    [InlineData("Items[].TotalPrice", nameof(ExtractedLineItem.TotalPrice), typeof(Money), true)]
    [InlineData("Items[].ProductCode", nameof(ExtractedLineItem.ProductCode), typeof(string), true)]
    public void Every_line_item_field_spec_11_2_consumes_lands_on_the_line(
        string azureField,
        string member,
        Type expected,
        bool nullable) =>
        AssertReceives<ExtractedLineItem>(azureField, member, expected, nullable);

    [Theory]
    [InlineData("TaxDetails[]", nameof(ExtractedVatDetail.Rate), typeof(decimal), true)]
    [InlineData("TaxDetails[]", nameof(ExtractedVatDetail.Amount), typeof(Money), false)]
    public void A_vat_line_carries_the_rate_and_the_amount_charged_at_it(
        string azureField,
        string member,
        Type expected,
        bool nullable) =>
        AssertReceives<ExtractedVatDetail>(azureField, member, expected, nullable);

    [Fact]
    public void An_amount_can_carry_the_currency_spec_11_2_says_azure_reports_per_field()
    {
        Assert.NotNull(typeof(Money).GetProperty(nameof(Money.CurrencyCode)));

        Assert.NotNull(
            typeof(ExtractedField<Money>).GetProperty(nameof(ExtractedField<Money>.Confidence)));
    }

    private static void AssertReceives<T>(
        string azureField,
        string member,
        Type expected,
        bool nullable)
    {
        var property = typeof(T).GetProperty(member, BindingFlags.Public | BindingFlags.Instance);

        Assert.True(
            property is not null,
            $"spec §11.2 maps the Azure field '{azureField}' onto {typeof(T).Name}.{member}, and "
            + "there is no such member. Either the mapping moved and this table was not updated, "
            + "or a field the specification consumes has nowhere to land.");

        Assert.Equal(
            expected,
            Nullable.GetUnderlyingType(property!.PropertyType) ?? property.PropertyType);

        Assert.Equal(nullable, IsNullable(property));
    }

    private static bool IsNullable(PropertyInfo property) =>
        property.PropertyType.IsValueType
            ? Nullable.GetUnderlyingType(property.PropertyType) is not null
            : new NullabilityInfoContext().Create(property).ReadState is NullabilityState.Nullable;
}
