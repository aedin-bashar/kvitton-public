using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Tests.Receipts;

public class ReceiptReadingsTests
{
    [Fact]
    public void An_empty_reading_narrows_to_an_empty_one()
    {
        var reading = ReceiptReadings.From(new ExtractedReceipt());

        Assert.Null(reading.Merchant);
        Assert.Null(reading.Total);
        Assert.Empty(reading.Items);
    }

    [Fact]
    public void The_fields_a_receipt_holds_come_through_untouched()
    {
        var extraction = Willys();

        var reading = ReceiptReadings.From(extraction);

        Assert.Same(extraction.Merchant, reading.Merchant);
        Assert.Same(extraction.TransactionDate, reading.TransactionDate);
        Assert.Same(extraction.TransactionTime, reading.TransactionTime);
        Assert.Same(extraction.TotalTax, reading.TotalTax);
        Assert.Same(extraction.Total, reading.Total);
    }

    [Fact]
    public void A_line_keeps_its_description_numbers_article_number_and_confidence()
    {
        var reading = ReceiptReadings.From(Willys());

        var line = Assert.Single(reading.Items, item => item.Values.Description == "BANAN");

        Assert.Equal(1.24m, line.Values.Quantity);
        Assert.Equal(12.02m, line.Values.UnitPrice);
        Assert.Equal(14.90m, line.Values.TotalPrice);
        Assert.Equal("7311070001234", line.Values.ProductCode);
        Assert.Equal(0.94m, line.Confidence);
    }

    [Fact]
    public void A_line_carries_no_vat_rate_because_no_provider_reports_one_per_line()
    {
        var reading = ReceiptReadings.From(Willys());

        Assert.All(reading.Items, item => Assert.Null(item.Values.VatRate));
    }

    [Fact]
    public void The_currency_is_the_total_s()
    {
        var reading = ReceiptReadings.From(Willys());

        Assert.Equal("SEK", reading.Total!.Value.CurrencyCode);
        Assert.Equal("SEK", reading.TotalTax!.Value.CurrencyCode);
    }

    [Fact]
    public void The_vat_breakdown_is_kept_now_that_spec_7_1_has_a_table_for_it()
    {
        var reading = ReceiptReadings.From(Willys());

        var line = Assert.Single(reading.VatBreakdown);

        Assert.Equal(6.00m, line.Rate);
        Assert.Equal(3.03m, line.Amount);
        Assert.Equal(0.965m, line.Confidence);
    }

    [Fact]
    public void A_vat_line_in_another_currency_is_dropped_like_a_subtotal_in_another_currency()
    {
        var extraction = new ExtractedReceipt
        {
            Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK")),
            TaxDetails =
            [
                new ExtractedVatDetail(6.00m, Money.From(3.03m, "SEK"), 0.96m),
                new ExtractedVatDetail(25.00m, Money.From(9.99m, "EUR"), 0.96m),
            ],
        };

        var line = Assert.Single(ReceiptReadings.From(extraction).VatBreakdown);

        Assert.Equal(6.00m, line.Rate);
    }

    [Theory]
    [InlineData("Subtotal")]
    [InlineData("TotalTax")]
    [InlineData("Tip")]
    public void With_no_total_the_currency_falls_to_the_next_amount_there_is(string field)
    {
        var amount = ExtractedField<Money>.Extracted(Money.From(9.50m, "NOK"));

        var extraction = field switch
        {
            "Subtotal" => new ExtractedReceipt { Subtotal = amount },
            "TotalTax" => new ExtractedReceipt { TotalTax = amount },
            _ => new ExtractedReceipt { Tip = amount },
        };

        var reading = ReceiptReadings.From(extraction);

        var kept = reading.Subtotal ?? reading.TotalTax ?? reading.Tip;

        Assert.Equal("NOK", kept!.Value.CurrencyCode);
    }

    [Fact]
    public void An_amount_in_another_currency_is_dropped_and_the_receipt_survives()
    {
        var extraction = new ExtractedReceipt
        {
            Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK")),
            Subtotal = ExtractedField<Money>.Extracted(Money.From(50.38m, "EUR")),
            TotalTax = ExtractedField<Money>.Extracted(Money.From(3.03m, "SEK")),
        };

        var reading = ReceiptReadings.From(extraction);

        Assert.Equal(Money.From(53.41m, "SEK"), reading.Total!.Value);
        Assert.Equal(Money.From(3.03m, "SEK"), reading.TotalTax!.Value);
        Assert.Null(reading.Subtotal);
    }

    [Fact]
    public void A_line_priced_in_another_currency_keeps_its_description_and_loses_its_numbers()
    {
        var extraction = new ExtractedReceipt
        {
            Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK")),
            Items =
            [
                new ExtractedLineItem
                {
                    Description = "BANAN",
                    UnitPrice = Money.From(1.20m, "EUR"),
                    TotalPrice = Money.From(1.49m, "EUR"),
                    Quantity = 1.24m,
                },
            ],
        };

        var line = Assert.Single(ReceiptReadings.From(extraction).Items);

        Assert.Equal("BANAN", line.Values.Description);
        Assert.Equal(1.24m, line.Values.Quantity);
        Assert.Null(line.Values.UnitPrice);
        Assert.Null(line.Values.TotalPrice);
    }

    [Fact]
    public void A_receipt_with_no_amounts_at_all_keeps_no_line_prices_either()
    {
        var extraction = new ExtractedReceipt
        {
            Items =
            [
                new ExtractedLineItem
                {
                    Description = "BANAN",
                    TotalPrice = Money.From(14.90m, "SEK"),
                },
            ],
        };

        var line = Assert.Single(ReceiptReadings.From(extraction).Items);

        Assert.Equal("BANAN", line.Values.Description);
        Assert.Null(line.Values.TotalPrice);
    }

    [Fact]
    public void The_lines_keep_the_order_the_provider_returned_them_in()
    {
        var reading = ReceiptReadings.From(Willys());

        Assert.Equal(
            ["BANAN", "ÄGG FRIGÅENDE 12P"],
            reading.Items.Select(item => item.Values.Description));
    }

    [Fact]
    public void There_is_nothing_to_narrow_from_when_there_is_nothing() =>
        Assert.Throws<ArgumentNullException>(() => ReceiptReadings.From(null!));

    private static ExtractedReceipt Willys() => new()
    {
        Merchant = ExtractedField<MerchantName>.Extracted(
            MerchantName.From("WILLY:S"),
            0.971m,
            "WILLY:S"),
        MerchantAddress = new ExtractedMerchantAddress(
            "14 Stora Exempels väg",
            "214 32",
            "Malmö",
            "SWE",
            0.92m),
        MerchantPhoneNumber = ExtractedField<string>.Extracted("+46 40 123456", 0.88m),
        TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 7, 25), 0.983m),
        TransactionTime = ExtractedField<TimeOnly>.Extracted(new TimeOnly(11, 16), 0.955m),
        TotalTax = ExtractedField<Money>.Extracted(Money.From(3.03m, "SEK"), 0.965m),
        Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK"), 0.979m),
        TaxDetails = [new ExtractedVatDetail(6.00m, Money.From(3.03m, "SEK"), 0.965m)],
        Items =
        [
            new ExtractedLineItem
            {
                Description = "BANAN",
                Quantity = 1.24m,
                UnitPrice = Money.From(12.02m, "SEK"),
                TotalPrice = Money.From(14.90m, "SEK"),
                ProductCode = "7311070001234",
                Confidence = 0.94m,
            },
            new ExtractedLineItem
            {
                Description = "ÄGG FRIGÅENDE 12P",
                TotalPrice = Money.From(38.51m, "SEK"),
                Confidence = 0.91m,
            },
        ],
    };
}
