using System.Globalization;
using System.Text.Json.Nodes;
using Azure.AI.DocumentIntelligence;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class AzureReceiptMapperFixtureTests
{
    private static readonly AzureReceiptMapper Mapper = new();

    public static TheoryData<string> Names()
    {
        var data = new TheoryData<string>();

        foreach (var name in AzureReadingFixtures.Names)
        {
            data.Add(name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_synthetic_reading_maps_to_the_expected_fields(string name)
    {
        var expected = Expectations.Single(expectation => expectation.Name == name);
        var receipt = Mapper.Map(AzureReadingFixtures.Reading(name));

        Assert.Equal(expected.Merchant, receipt.Merchant!.Value.Value);
        Assert.Equal(expected.NormalisedKey, receipt.Merchant.Value.NormalisedKey);
        Assert.Equal(expected.Address, receipt.MerchantAddress);
        Assert.Equal(expected.PhoneNumber, receipt.MerchantPhoneNumber?.Value);
        Assert.Equal(expected.Date, receipt.TransactionDate!.Value);
        Assert.Equal(expected.Time, receipt.TransactionTime!.Value);
        Assert.Equal(Money.From(expected.Total, "SEK"), receipt.Total!.Value);
        Assert.Equal(Money.From(expected.TotalTax, "SEK"), receipt.TotalTax!.Value);

        var vat = Assert.Single(receipt.TaxDetails);

        Assert.Equal(expected.VatRate, vat.Rate);
        Assert.Equal(Money.From(expected.VatAmount, "SEK"), vat.Amount);

        Assert.Equal(expected.Items, receipt.Items.Count);
        Assert.Equal(expected.FirstItem, receipt.Items[0].Description);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void No_reading_carries_a_subtotal_or_a_tip(string name)
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading(name));

        Assert.Null(receipt.Subtotal);
        Assert.Null(receipt.Tip);
    }

    [Fact]
    public void The_shops_telephone_number_is_read_on_four_of_the_six()
    {
        var read = AzureReadingFixtures.Names
            .Select(name => Mapper.Map(AzureReadingFixtures.Reading(name)))
            .Count(receipt => receipt.MerchantPhoneNumber is not null);

        Assert.Equal(4, read);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_reading_carries_a_merchant_a_day_a_total_and_a_line(string name)
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading(name));

        Assert.NotNull(receipt.Merchant);
        Assert.NotNull(receipt.MerchantAddress);
        Assert.NotNull(receipt.TransactionDate);
        Assert.NotNull(receipt.TransactionTime);
        Assert.NotNull(receipt.Total);
        Assert.NotNull(receipt.TotalTax);
        Assert.NotEmpty(receipt.TaxDetails);
        Assert.NotEmpty(receipt.Items);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_vat_rate_is_a_rate_a_swedish_receipt_charges(string name)
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading(name));

        foreach (var detail in receipt.TaxDetails)
        {
            Assert.Contains(detail.Rate, new decimal?[] { 25.00m, 12.00m, 6.00m });
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void The_vat_summary_is_one_rate_that_accounts_for_the_whole_tax(string name)
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading(name));

        var detail = Assert.Single(receipt.TaxDetails);

        Assert.Equal(receipt.TotalTax!.Value, detail.Amount);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_amount_is_in_kronor_and_none_of_them_was_assumed(string name)
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading(name));

        foreach (var amount in AmountsOf(receipt))
        {
            Assert.Equal("SEK", amount.Value.CurrencyCode);
            Assert.True(
                amount.Confidence > AzureReceiptMapper.AssumedCurrencyConfidence,
                $"{name}: an amount came back at {amount.Confidence}, at or below the cap that "
                    + "spec §11.2 puts on an assumed currency.");
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void The_country_comes_back_in_three_letters(string name)
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading(name));

        Assert.Equal("SWE", receipt.MerchantAddress!.CountryCode);
    }

    [Fact]
    public void A_street_line_arrives_in_the_services_word_order_rather_than_the_tills()
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading("sample-01"));

        Assert.Equal("1 Exempelvägen", receipt.MerchantAddress!.StreetAddress);
    }

    [Theory]
    [InlineData("sample-02", "Teststad")]
    [InlineData("sample-06", "Teststad")]
    public void An_address_with_no_street_line_is_still_an_address(string name, string city)
    {
        var address = Mapper.Map(AzureReadingFixtures.Reading(name)).MerchantAddress;

        Assert.NotNull(address);
        Assert.Null(address.StreetAddress);
        Assert.Equal(city, address.City);
    }

    [Fact]
    public void A_postal_code_keeps_the_prefix_the_till_printed()
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading("sample-01"));

        Assert.Equal("SE-111 22", receipt.MerchantAddress!.PostalCode);
    }

    [Fact]
    public void A_two_digit_date_is_read_as_the_day_the_service_resolved()
    {
        var date = Mapper.Map(AzureReadingFixtures.Reading("sample-05")).TransactionDate;

        Assert.Equal(new DateOnly(2025, 3, 5), date!.Value);
        Assert.Equal("25.03.05", date.OriginalText);
    }

    [Theory]
    [InlineData("sample-03", 12, 18, 17)]
    [InlineData("sample-05", 12, 27, 42)]
    [InlineData("sample-01", 10, 15, 0)]
    public void A_time_is_read_to_the_precision_the_till_printed(
        string name,
        int hour,
        int minute,
        int second)
    {
        var time = Mapper.Map(AzureReadingFixtures.Reading(name)).TransactionTime;

        Assert.Equal(new TimeOnly(hour, minute, second), time!.Value);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_line_is_one_the_database_can_hold(string name)
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading(name));

        foreach (var item in receipt.Items)
        {
            Assert.NotEmpty(item.Description);
            Assert.InRange(item.Description.Length, 1, 300);
            Assert.NotNull(item.TotalPrice);

            if (item.ProductCode is { } code)
            {
                Assert.InRange(code.Length, 1, 100);
            }
        }
    }

    [Fact]
    public void A_unit_price_and_a_quantity_are_the_exception_rather_than_the_rule()
    {
        var items = AzureReadingFixtures.Names
            .SelectMany(name => Mapper.Map(AzureReadingFixtures.Reading(name)).Items)
            .ToArray();

        Assert.Equal(17, items.Length);
        Assert.Equal(6, items.Count(item => item.UnitPrice is not null));
        Assert.Equal(8, items.Count(item => item.Quantity is not null));
    }

    [Fact]
    public void Weighed_goods_carry_the_weight_and_the_price_per_kilo()
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading("sample-03"));

        var pears = receipt.Items[1];

        Assert.Equal("PARON ANJOU", pears.Description);
        Assert.Equal(0.865m, pears.Quantity);
        Assert.Equal(Money.From(14.95m, "SEK"), pears.UnitPrice);
        Assert.Equal(Money.From(12.93m, "SEK"), pears.TotalPrice);
    }

    [Fact]
    public void An_article_number_is_kept_as_the_till_printed_it()
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading("sample-04"));

        Assert.Equal("100000001,", Assert.Single(receipt.Items).ProductCode);
    }

    [Fact]
    public void A_line_that_cost_nothing_is_still_a_line()
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading("sample-05"));

        var handout = receipt.Items[1];

        Assert.Equal("Gratis leverans", handout.Description);
        Assert.Equal(Money.From(0m, "SEK"), handout.TotalPrice);
    }

    [Fact]
    public void A_punctuated_shop_sign_splits_the_key_the_seeded_rules_match_on()
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading("sample-02"));

        Assert.Equal("DEMO:S", receipt.Merchant!.Value.Value);
        Assert.Equal("demo s", receipt.Merchant.Value.NormalisedKey);
    }

    [Fact]
    public void The_text_the_till_printed_is_kept_beside_the_value()
    {
        var receipt = Mapper.Map(AzureReadingFixtures.Reading("sample-02"));

        Assert.Equal(Money.From(53.41m, "SEK"), receipt.Total!.Value);
        Assert.Equal("53,41 SEK", receipt.Total.OriginalText);
    }

    [Theory]
    [InlineData("sv-SE")]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    public void A_reading_maps_the_same_way_under_any_culture(string culture)
    {
        var invariant = Mapper.Map(AzureReadingFixtures.Reading("sample-03"));
        ExtractedReceipt? underCulture = null;

        var thread = new Thread(() =>
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            underCulture = Mapper.Map(AzureReadingFixtures.Reading("sample-03"));
        });

        thread.Start();
        thread.Join();

        Assert.NotNull(underCulture);
        Assert.Equal(invariant.Merchant!.Value, underCulture.Merchant!.Value);
        Assert.Equal(invariant.TransactionDate!.Value, underCulture.TransactionDate!.Value);
        Assert.Equal(invariant.Total!.Value, underCulture.Total!.Value);
        Assert.Equal(invariant.TaxDetails[0].Rate, underCulture.TaxDetails[0].Rate);
        Assert.Equal(
            invariant.Items.Select(item => item.Description),
            underCulture.Items.Select(item => item.Description));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_reading_that_recognised_nothing_is_an_empty_receipt(string name)
    {
        var receipt = Mapper.Map(Keeping(name));

        Assert.Null(receipt.Merchant);
        Assert.Null(receipt.MerchantAddress);
        Assert.Null(receipt.MerchantPhoneNumber);
        Assert.Null(receipt.TransactionDate);
        Assert.Null(receipt.TransactionTime);
        Assert.Null(receipt.Total);
        Assert.Null(receipt.TotalTax);
        Assert.Empty(receipt.TaxDetails);
        Assert.Empty(receipt.Items);
    }

    [Fact]
    public void A_reading_with_nothing_but_a_total_is_still_a_receipt()
    {
        var receipt = Mapper.Map(Keeping("sample-05", "Total"));

        Assert.Equal(Money.From(750.00m, "SEK"), receipt.Total!.Value);
        Assert.Null(receipt.Merchant);
        Assert.Null(receipt.TransactionDate);
        Assert.Empty(receipt.Items);
    }

    [Fact]
    public void A_reading_that_lost_its_merchant_keeps_the_purchase()
    {
        var receipt = Mapper.Map(
            Without(
                "sample-01",
                "MerchantName",
                "MerchantAddress",
                "MerchantPhoneNumber",
                "CountryRegion"));

        Assert.Null(receipt.Merchant);
        Assert.Null(receipt.MerchantAddress);
        Assert.Null(receipt.MerchantPhoneNumber);

        Assert.Equal(Money.From(60.00m, "SEK"), receipt.Total!.Value);
        Assert.Equal(new DateOnly(2025, 3, 1), receipt.TransactionDate!.Value);
        Assert.Equal(3, receipt.Items.Count);
    }

    [Fact]
    public void A_reading_with_no_country_row_still_has_an_address()
    {
        var receipt = Mapper.Map(Without("sample-03", "CountryRegion"));

        Assert.Equal(
            new ExtractedMerchantAddress("3 Exempelvägen", "111 23", "Teststad", null, 0.98m),
            receipt.MerchantAddress);
    }

    [Fact]
    public void A_reading_that_lost_its_lines_keeps_its_totals()
    {
        var receipt = Mapper.Map(Without("sample-06", "Items", "TaxDetails"));

        Assert.Empty(receipt.Items);
        Assert.Empty(receipt.TaxDetails);
        Assert.Equal(Money.From(125.00m, "SEK"), receipt.Total!.Value);
        Assert.Equal(Money.From(25.00m, "SEK"), receipt.TotalTax!.Value);
        Assert.Equal("Exempelsport", receipt.Merchant!.Value.Value);
    }

    private static IEnumerable<ExtractedField<Money>> AmountsOf(ExtractedReceipt receipt)
    {
        foreach (var amount in new[] { receipt.Subtotal, receipt.TotalTax, receipt.Tip, receipt.Total })
        {
            if (amount is not null)
            {
                yield return amount;
            }
        }
    }

    private static AnalyzeResult Without(string name, params string[] removed) =>
        Rewritten(name, fields => Array.ForEach(removed, field => fields.Remove(field)));

    private static AnalyzeResult Keeping(string name, params string[] kept) =>
        Rewritten(
            name,
            fields =>
            {
                foreach (var field in fields.Select(pair => pair.Key).Except(kept).ToArray())
                {
                    fields.Remove(field);
                }
            });

    private static AnalyzeResult Rewritten(string name, Action<JsonObject> edit)
    {
        var analysis = JsonNode.Parse(AzureReadingFixtures.AnalyzeResultJson(name))!;

        edit(analysis["documents"]![0]!["fields"]!.AsObject());

        return AzureReadings.From(analysis.ToJsonString());
    }

    private sealed record ReadingExpectation(
        string Name,
        string Merchant,
        string NormalisedKey,
        ExtractedMerchantAddress Address,
        string? PhoneNumber,
        DateOnly Date,
        TimeOnly Time,
        decimal Total,
        decimal TotalTax,
        decimal VatRate,
        decimal VatAmount,
        int Items,
        string FirstItem);

    private static IReadOnlyList<ReadingExpectation> Expectations { get; } =
    [
        new ReadingExpectation(
            "sample-01",
            "Testboden AB",
            "testboden ab",
            new ExtractedMerchantAddress("1 Exempelvägen", "SE-111 22", "Teststad", "SWE", 0.98m),
            "+46701740001",
            new DateOnly(2025, 3, 1),
            new TimeOnly(10, 15, 0),
            60m,
            12m,
            25m,
            12m,
            3,
            "Ritblock"),
        new ReadingExpectation(
            "sample-02",
            "DEMO:S",
            "demo s",
            new ExtractedMerchantAddress(null, null, "Teststad", "SWE", 0.98m),
            "+46701740002",
            new DateOnly(2025, 3, 2),
            new TimeOnly(10, 16, 0),
            53.41m,
            3.03m,
            6m,
            3.03m,
            2,
            "Bok"),
        new ReadingExpectation(
            "sample-03",
            "Testhallen",
            "testhallen",
            new ExtractedMerchantAddress("3 Exempelvägen", "111 23", "Teststad", "SWE", 0.98m),
            "+46701740003",
            new DateOnly(2025, 3, 3),
            new TimeOnly(12, 18, 17),
            106m,
            6m,
            6m,
            6m,
            7,
            "Testvara"),
        new ReadingExpectation(
            "sample-04",
            "Demobutiken AB(1)",
            "demobutiken ab 1",
            new ExtractedMerchantAddress("4 Exempelvägen", "111 24", "Teststad", "SWE", 0.98m),
            null,
            new DateOnly(2025, 3, 4),
            new TimeOnly(10, 17, 0),
            250m,
            50m,
            25m,
            50m,
            1,
            "Tröja"),
        new ReadingExpectation(
            "sample-05",
            "Testmöbler",
            "testmöbler",
            new ExtractedMerchantAddress("5 Exempelvägen", "11125", "Teststad", "SWE", 0.98m),
            null,
            new DateOnly(2025, 3, 5),
            new TimeOnly(12, 27, 42),
            750m,
            150m,
            25m,
            150m,
            2,
            "Stol"),
        new ReadingExpectation(
            "sample-06",
            "Exempelsport",
            "exempelsport",
            new ExtractedMerchantAddress(null, "11126", "Teststad", "SWE", 0.98m),
            "+46701740006",
            new DateOnly(2025, 3, 6),
            new TimeOnly(10, 18, 0),
            125m,
            25m,
            25m,
            25m,
            2,
            "Boll"),
    ];
}
