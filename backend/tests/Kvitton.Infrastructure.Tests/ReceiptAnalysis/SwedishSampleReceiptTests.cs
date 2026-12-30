using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.Fake;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class SwedishSampleReceiptTests
{
    private static readonly DateOnly ADay = new(2026, 5, 14);

    public static TheoryData<int> EverySample
    {
        get
        {
            var data = new TheoryData<int>();

            for (var index = 0; index < SwedishSampleReceipts.Count; index++)
            {
                data.Add(index);
            }

            return data;
        }
    }

    [Fact]
    public void There_are_six_of_them() => Assert.Equal(6, SwedishSampleReceipts.Count);

    [Theory]
    [MemberData(nameof(EverySample))]
    public void Every_sample_is_a_swedish_receipt_with_a_total_and_a_line(int index)
    {
        var receipt = SwedishSampleReceipts.Sample(index, ADay);

        Assert.NotNull(receipt.Merchant);
        Assert.NotNull(receipt.Total);
        Assert.Equal("SEK", receipt.Total.Value.CurrencyCode);
        Assert.NotEmpty(receipt.Items);
    }

    [Theory]
    [MemberData(nameof(EverySample))]
    public void The_lines_add_up_to_what_was_paid(int index)
    {
        var receipt = SwedishSampleReceipts.Sample(index, ADay);

        var lines = receipt.Items.Sum(item => item.TotalPrice?.Amount ?? 0m);
        var tip = receipt.Tip?.Value.Amount ?? 0m;

        Assert.Equal(receipt.Total!.Value.Amount, lines + tip);
    }

    [Theory]
    [MemberData(nameof(EverySample))]
    public void The_subtotal_and_the_tax_add_up_to_the_total(int index)
    {
        var receipt = SwedishSampleReceipts.Sample(index, ADay);

        if (receipt.Subtotal is null || receipt.TotalTax is null)
        {
            return;
        }

        var tip = receipt.Tip?.Value.Amount ?? 0m;

        Assert.Equal(
            receipt.Total!.Value.Amount,
            receipt.Subtotal.Value.Amount + receipt.TotalTax.Value.Amount + tip);
    }

    [Theory]
    [MemberData(nameof(EverySample))]
    public void The_vat_lines_break_down_the_tax_at_rates_sweden_charges(int index)
    {
        var receipt = SwedishSampleReceipts.Sample(index, ADay);

        if (receipt.TotalTax is null)
        {
            Assert.Empty(receipt.TaxDetails);
            return;
        }

        Assert.Equal(
            receipt.TotalTax.Value.Amount,
            receipt.TaxDetails.Sum(detail => detail.Amount.Amount));

        foreach (var detail in receipt.TaxDetails)
        {
            Assert.Contains(detail.Rate, new decimal?[] { 25.00m, 12.00m, 6.00m });
            Assert.True(detail.Amount.Amount > 0m);
        }
    }

    [Theory]
    [MemberData(nameof(EverySample))]
    public void Every_confidence_is_a_fraction_the_review_screen_can_show_as_a_percentage(int index)
    {
        var receipt = SwedishSampleReceipts.Sample(index, ADay);

        foreach (var confidence in Confidences(receipt))
        {
            Assert.InRange(confidence, 0m, 1m);
        }
    }

    [Fact]
    public void At_least_one_sample_is_confident_enough_for_the_one_tap_confirm() =>
        Assert.Contains(
            EverySampleOn(ADay),
            receipt => Confidences(receipt).All(confidence => confidence >= 0.90m)
                && receipt.Subtotal is not null
                && receipt.TotalTax is not null
                && receipt.Tip is null);

    [Fact]
    public void At_least_one_sample_has_fields_worth_highlighting() =>
        Assert.Contains(
            EverySampleOn(ADay),
            receipt => Confidences(receipt).Any(confidence => confidence < 0.90m));

    [Fact]
    public void At_least_one_sample_is_missing_most_of_itself() =>
        Assert.Contains(
            EverySampleOn(ADay),
            receipt => receipt.TransactionDate is null
                && receipt.Subtotal is null
                && receipt.TotalTax is null
                && receipt.MerchantAddress is null
                && receipt.TaxDetails.Count is 0);

    [Fact]
    public void Most_samples_carry_a_swedish_address_to_geocode() =>
        Assert.Equal(
            5,
            EverySampleOn(ADay).Count(receipt => receipt.MerchantAddress?.CountryCode == "SE"));

    [Theory]
    [MemberData(nameof(EverySample))]
    public void A_sample_is_the_same_receipt_every_time(int index)
    {
        var first = SwedishSampleReceipts.Sample(index, ADay);
        var second = SwedishSampleReceipts.Sample(index, ADay);

        Assert.Equal(first.Merchant, second.Merchant);
        Assert.Equal(first.Total, second.Total);
        Assert.Equal(first.TransactionDate, second.TransactionDate);
        Assert.Equal(first.MerchantAddress, second.MerchantAddress);
        Assert.Equal(first.Items, second.Items);
        Assert.Equal(first.TaxDetails, second.TaxDetails);
    }

    [Fact]
    public void A_sample_that_does_not_exist_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SwedishSampleReceipts.Sample(-1, ADay));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => SwedishSampleReceipts.Sample(SwedishSampleReceipts.Count, ADay));
    }

    private static IEnumerable<ExtractedReceipt> EverySampleOn(DateOnly day) =>
        Enumerable
            .Range(0, SwedishSampleReceipts.Count)
            .Select(index => SwedishSampleReceipts.Sample(index, day));

    private static IEnumerable<decimal> Confidences(ExtractedReceipt receipt)
    {
        IEnumerable<decimal?> reported =
        [
            receipt.Merchant?.Confidence,
            receipt.MerchantAddress?.Confidence,
            receipt.MerchantPhoneNumber?.Confidence,
            receipt.TransactionDate?.Confidence,
            receipt.TransactionTime?.Confidence,
            receipt.Subtotal?.Confidence,
            receipt.TotalTax?.Confidence,
            receipt.Tip?.Confidence,
            receipt.Total?.Confidence,
            .. receipt.TaxDetails.Select(detail => detail.Confidence),
            .. receipt.Items.Select(item => item.Confidence),
        ];

        return reported.Where(confidence => confidence is not null).Select(confidence => confidence!.Value);
    }
}
