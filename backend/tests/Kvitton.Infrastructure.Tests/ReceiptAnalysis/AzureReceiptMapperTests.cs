using System.ClientModel.Primitives;
using System.Globalization;
using Azure.AI.DocumentIntelligence;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class AzureReceiptMapperTests
{
    private static readonly AzureReceiptMapper Mapper = new();

    [Fact]
    public void Every_row_in_the_table_lands_where_the_spec_says()
    {
        var receipt = Mapper.Map(AzureReadings.Of(WholeReceipt));

        Assert.Equal("ICA Maxi Stormarknad Höganäs", receipt.Merchant!.Value.Value);
        Assert.Equal("ica maxi stormarknad höganäs", receipt.Merchant.Value.NormalisedKey);
        Assert.Equal(0.985m, receipt.Merchant.Confidence);
        Assert.Equal("ICA MAXI STORMARKNAD", receipt.Merchant.OriginalText);

        Assert.Equal(
            new ExtractedMerchantAddress("Väsbyvägen 2", "263 62", "Höganäs", "SE", 0.96m),
            receipt.MerchantAddress);

        Assert.Equal("+46423377000", receipt.MerchantPhoneNumber!.Value);
        Assert.Equal(new DateOnly(2026, 6, 30), receipt.TransactionDate!.Value);
        Assert.Equal(new TimeOnly(17, 42), receipt.TransactionTime!.Value);

        Assert.Equal(Money.From(189.42m, "SEK"), receipt.Subtotal!.Value);
        Assert.Equal(Money.From(32.38m, "SEK"), receipt.TotalTax!.Value);
        Assert.Equal(Money.From(4.00m, "SEK"), receipt.Tip!.Value);
        Assert.Equal(Money.From(221.80m, "SEK"), receipt.Total!.Value);

        Assert.Collection(
            receipt.TaxDetails,
            first =>
            {
                Assert.Equal(12.00m, first.Rate);
                Assert.Equal(Money.From(13.82m, "SEK"), first.Amount);
            },
            second =>
            {
                Assert.Equal(25.00m, second.Rate);
                Assert.Equal(Money.From(18.56m, "SEK"), second.Amount);
            });

        var item = Assert.Single(receipt.Items);

        Assert.Equal("ARLA MELLANMJÖLK 1,5L", item.Description);
        Assert.Equal(2m, item.Quantity);
        Assert.Equal(Money.From(18.50m, "SEK"), item.UnitPrice);
        Assert.Equal(Money.From(37.00m, "SEK"), item.TotalPrice);
        Assert.Equal("7310865004703", item.ProductCode);
        Assert.Equal(0.98m, item.Confidence);
    }

    [Fact]
    public void A_reading_with_no_documents_is_an_empty_receipt()
    {
        var receipt = Mapper.Map(AzureReadings.From(NoDocuments));

        Assert.Null(receipt.Merchant);
        Assert.Null(receipt.MerchantAddress);
        Assert.Null(receipt.MerchantPhoneNumber);
        Assert.Null(receipt.TransactionDate);
        Assert.Null(receipt.TransactionTime);
        Assert.Null(receipt.Subtotal);
        Assert.Null(receipt.TotalTax);
        Assert.Null(receipt.Tip);
        Assert.Null(receipt.Total);
        Assert.Empty(receipt.TaxDetails);
        Assert.Empty(receipt.Items);
    }

    [Fact]
    public void A_document_with_no_fields_is_an_empty_receipt()
    {
        var receipt = Mapper.Map(AzureReadings.Of("{}"));

        Assert.Null(receipt.Total);
        Assert.Empty(receipt.Items);
    }

    [Fact]
    public void The_first_document_that_carries_fields_is_the_receipt()
    {
        var receipt = Mapper.Map(AzureReadings.From(TwoDocuments));

        Assert.Equal(Money.From(221.80m, "SEK"), receipt.Total!.Value);
    }

    [Fact]
    public void There_is_nothing_to_map_without_a_reading() =>
        Assert.Throws<ArgumentNullException>(() => Mapper.Map(null!));

    [Fact]
    public void A_merchant_name_is_read_with_the_key_that_resolves_it()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "MerchantName": { "type": "string", "valueString": "Kjell & Company",
                  "content": "KJELL & COMPANY", "confidence": 0.93 } }
                """));

        Assert.Equal("Kjell & Company", receipt.Merchant!.Value.Value);
        Assert.Equal("kjell company", receipt.Merchant.Value.NormalisedKey);
    }

    [Fact]
    public void A_field_that_arrived_in_another_shape_is_read_as_printed()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "MerchantName": { "type": "selectionMark", "content": "PRESSBYRÅN",
                  "confidence": 0.61 } }
                """));

        Assert.Equal("PRESSBYRÅN", receipt.Merchant!.Value.Value);
    }

    [Theory]
    [InlineData("***")]
    [InlineData("   ")]
    [InlineData("")]
    public void A_merchant_name_that_is_not_a_name_is_no_field(string value)
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                $$"""
                  { "MerchantName": { "type": "string", "valueString": "{{value}}",
                    "content": "{{value}}", "confidence": 0.4 } }
                  """));

        Assert.Null(receipt.Merchant);
    }

    [Fact]
    public void A_merchant_name_longer_than_the_column_is_no_field()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                $$"""
                  { "MerchantName": { "type": "string",
                    "valueString": "{{new string('K', MerchantName.MaxLength + 1)}}",
                    "confidence": 0.4 } }
                  """));

        Assert.Null(receipt.Merchant);
    }

    [Fact]
    public void An_address_is_kept_as_the_service_split_it()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "MerchantAddress": { "type": "address", "valueAddress": {
                    "houseNumber": "2", "road": "Väsbyvägen", "streetAddress": "Väsbyvägen 2",
                    "postalCode": "263 62", "city": "Höganäs", "countryRegion": "SE" },
                  "content": "Väsbyvägen 2, 263 62 Höganäs", "confidence": 0.96 } }
                """));

        Assert.Equal(
            new ExtractedMerchantAddress("Väsbyvägen 2", "263 62", "Höganäs", "SE", 0.96m),
            receipt.MerchantAddress);
    }

    [Fact]
    public void The_country_comes_from_its_own_row()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                {
                  "MerchantAddress": { "type": "address",
                    "valueAddress": { "city": "Höganäs", "countryRegion": "SWE" },
                    "confidence": 0.9 },
                  "CountryRegion": { "type": "countryRegion", "valueCountryRegion": "SE",
                    "content": "SVERIGE", "confidence": 0.88 }
                }
                """));

        Assert.Equal("SE", receipt.MerchantAddress!.CountryCode);
    }

    [Fact]
    public void The_addresss_own_country_is_used_when_there_is_no_country_row()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "MerchantAddress": { "type": "address",
                  "valueAddress": { "city": "Höganäs", "countryRegion": "SWE" },
                  "confidence": 0.9 } }
                """));

        Assert.Equal("SWE", receipt.MerchantAddress!.CountryCode);
    }

    [Fact]
    public void An_address_that_arrived_as_text_is_kept_as_the_street_line()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "MerchantAddress": { "type": "string",
                  "valueString": "Väsbyvägen 2, 263 62 Höganäs", "confidence": 0.71 } }
                """));

        Assert.Equal(
            new ExtractedMerchantAddress("Väsbyvägen 2, 263 62 Höganäs", null, null, null, 0.71m),
            receipt.MerchantAddress);
    }

    [Fact]
    public void A_country_on_its_own_is_still_an_address()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "CountryRegion": { "type": "countryRegion", "valueCountryRegion": "SE",
                  "confidence": 0.88 } }
                """));

        Assert.Equal(new ExtractedMerchantAddress(null, null, null, "SE", 0.88m), receipt.MerchantAddress);
    }

    [Fact]
    public void An_address_with_nothing_in_it_is_no_address()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "MerchantAddress": { "type": "address", "valueAddress": { "road": "Väsbyvägen" },
                  "confidence": 0.6 } }
                """));

        Assert.Null(receipt.MerchantAddress);
    }

    [Fact]
    public void A_phone_number_is_read_with_what_was_printed()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "MerchantPhoneNumber": { "type": "phoneNumber", "valuePhoneNumber": "+46423377000",
                  "content": "042-33 77 00", "confidence": 0.94 } }
                """));

        Assert.Equal("+46423377000", receipt.MerchantPhoneNumber!.Value);
        Assert.Equal("042-33 77 00", receipt.MerchantPhoneNumber.OriginalText);
        Assert.Equal(0.94m, receipt.MerchantPhoneNumber.Confidence);
    }

    [Fact]
    public void A_transaction_date_is_the_calendar_day_that_was_printed()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "TransactionDate": { "type": "date", "valueDate": "2026-06-30",
                  "content": "2026-06-30", "confidence": 0.98 } }
                """));

        Assert.Equal(new DateOnly(2026, 6, 30), receipt.TransactionDate!.Value);
        Assert.Equal("2026-06-30", receipt.TransactionDate.OriginalText);
    }

    [Fact]
    public void A_transaction_date_is_not_moved_by_a_time_zone()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "TransactionDate": { "type": "date", "valueDate": "2026-07-01T00:30:00+02:00",
                  "content": "2026-07-01", "confidence": 0.9 } }
                """));

        Assert.Equal(new DateOnly(2026, 7, 1), receipt.TransactionDate!.Value);
    }

    [Fact]
    public void A_transaction_time_is_a_wall_clock()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "TransactionTime": { "type": "time", "valueTime": "17:42:00",
                  "content": "17:42", "confidence": 0.96 } }
                """));

        Assert.Equal(new TimeOnly(17, 42), receipt.TransactionTime!.Value);
    }

    [Fact]
    public void A_time_that_is_not_a_time_of_day_is_no_field()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "TransactionTime": { "type": "time", "valueTime": "1.00:00:00",
                  "confidence": 0.3 } }
                """));

        Assert.Null(receipt.TransactionTime);
    }

    [Fact]
    public void An_amount_carries_the_currency_the_service_named()
    {
        var receipt = Mapper.Map(AzureReadings.Of(Currency("Total", 221.80, "SEK", 0.99)));

        Assert.Equal(Money.From(221.80m, "SEK"), receipt.Total!.Value);
        Assert.Equal(0.99m, receipt.Total.Confidence);
    }

    [Fact]
    public void An_amount_with_no_currency_is_read_as_kronor_and_marked_for_review()
    {
        var receipt = Mapper.Map(AzureReadings.Of(Currency("Total", 221.80, code: null, 0.99)));

        Assert.Equal(Money.From(221.80m, "SEK"), receipt.Total!.Value);
        Assert.Equal(AzureReceiptMapper.AssumedCurrencyConfidence, receipt.Total.Confidence);
    }

    [Fact]
    public void An_amount_with_no_currency_and_no_confidence_is_marked_all_the_same()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "Total": { "type": "currency", "valueCurrency": { "amount": 221.80 } } }
                """));

        Assert.Equal(AzureReceiptMapper.AssumedCurrencyConfidence, receipt.Total!.Confidence);
    }

    [Fact]
    public void An_amount_the_service_was_unsure_of_keeps_its_own_confidence()
    {
        var receipt = Mapper.Map(AzureReadings.Of(Currency("Total", 46.00, code: null, 0.58)));

        Assert.Equal(0.58m, receipt.Total!.Confidence);
    }

    [Fact]
    public void A_currency_code_that_is_not_one_is_read_as_kronor()
    {
        var receipt = Mapper.Map(AzureReadings.Of(Currency("Total", 221.80, "kr", 0.99)));

        Assert.Equal(Money.From(221.80m, "SEK"), receipt.Total!.Value);
        Assert.Equal(AzureReceiptMapper.AssumedCurrencyConfidence, receipt.Total.Confidence);
    }

    [Fact]
    public void An_amount_that_arrived_as_a_bare_number_is_still_an_amount()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "Total": { "type": "number", "valueNumber": 221.80, "content": "221,80",
                  "confidence": 0.99 } }
                """));

        Assert.Equal(Money.From(221.80m, "SEK"), receipt.Total!.Value);
        Assert.Equal(AzureReceiptMapper.AssumedCurrencyConfidence, receipt.Total.Confidence);
    }

    [Fact]
    public void An_amount_is_rounded_to_the_two_places_storage_holds()
    {
        var receipt = Mapper.Map(AzureReadings.Of(Currency("Total", 0.125, "SEK", 0.9)));

        Assert.Equal(Money.From(0.13m, "SEK"), receipt.Total!.Value);
    }

    [Fact]
    public void An_amount_too_large_to_store_is_no_reading()
    {
        var receipt = Mapper.Map(AzureReadings.Of(Currency("Total", 1e18, "SEK", 0.9)));

        Assert.Null(receipt.Total);
    }

    [Fact]
    public void An_amount_field_with_no_number_in_it_is_no_field()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "Total": { "type": "currency", "content": "SUMMA", "confidence": 0.4 } }
                """));

        Assert.Null(receipt.Total);
    }

    [Fact]
    public void A_confidence_the_service_did_not_give_is_not_invented()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "MerchantName": { "type": "string", "valueString": "ICA Maxi" } }
                """));

        Assert.Null(receipt.Merchant!.Confidence);
    }

    [Fact]
    public void A_confidence_outside_zero_to_one_is_brought_back_in()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "MerchantName": { "type": "string", "valueString": "ICA Maxi", "confidence": 1.5 } }
                """));

        Assert.Equal(1m, receipt.Merchant!.Confidence);
    }

    [Fact]
    public void The_original_text_is_what_was_printed()
    {
        var receipt = Mapper.Map(AzureReadings.Of(Currency("Total", 221.80, "SEK", 0.99)));

        Assert.Equal("221,80", receipt.Total!.OriginalText);
    }

    [Fact]
    public void A_vat_line_carries_its_rate_and_its_amount()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "TaxDetails": { "type": "array", "valueArray": [
                  { "type": "object", "confidence": 0.96, "valueObject": {
                    "Rate": { "type": "number", "valueNumber": 12 },
                    "Amount": { "type": "currency",
                      "valueCurrency": { "amount": 13.82, "currencyCode": "SEK" } } } } ] } }
                """));

        var line = Assert.Single(receipt.TaxDetails);

        Assert.Equal(12.00m, line.Rate);
        Assert.Equal(Money.From(13.82m, "SEK"), line.Amount);
        Assert.Equal(0.96m, line.Confidence);
    }

    [Theory]
    [InlineData("25 %", 25.00)]
    [InlineData("25%", 25.00)]
    [InlineData("12,5 %", 12.50)]
    [InlineData("6", 6.00)]
    public void A_rate_printed_as_a_percentage_is_read_as_one(string printed, double expected)
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                TaxLine(
                    $$"""
                      "Rate": { "type": "string", "valueString": "{{printed}}" },
                      """)));

        Assert.Equal((decimal)expected, Assert.Single(receipt.TaxDetails).Rate);
    }

    [Theory]
    [InlineData(0.25, 25.00)]
    [InlineData(0.12, 12.00)]
    [InlineData(0.06, 6.00)]
    [InlineData(0.0, 0.00)]
    [InlineData(1.0, 100.00)]
    [InlineData(25.0, 25.00)]
    [InlineData(12.0, 12.00)]
    public void A_rate_the_service_typed_as_a_fraction_is_read_as_a_percentage(
        double reported,
        double expected)
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                TaxLine(
                    $$"""
                      "Rate": { "type": "number", "valueNumber": {{reported.ToString("0.0#", CultureInfo.InvariantCulture)}} },
                      """)));

        Assert.Equal((decimal)expected, Assert.Single(receipt.TaxDetails).Rate);
    }

    [Fact]
    public void A_rate_that_is_not_a_number_leaves_the_line_without_one()
    {
        var receipt = Mapper.Map(AzureReadings.Of(TaxLine("""
            "Rate": { "type": "string", "valueString": "MOMS" },
            """)));

        Assert.Null(Assert.Single(receipt.TaxDetails).Rate);
    }

    [Fact]
    public void A_vat_line_with_no_amount_is_dropped()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "TaxDetails": { "type": "array", "valueArray": [
                  { "type": "object", "valueObject": {
                    "Rate": { "type": "number", "valueNumber": 25 } } } ] } }
                """));

        Assert.Empty(receipt.TaxDetails);
    }

    [Fact]
    public void A_receipt_with_no_vat_summary_has_an_empty_list()
    {
        var receipt = Mapper.Map(AzureReadings.Of(Currency("Total", 46.00, "SEK", 0.58)));

        Assert.Empty(receipt.TaxDetails);
    }

    [Fact]
    public void A_line_carries_everything_the_till_printed()
    {
        var receipt = Mapper.Map(AzureReadings.Of(WholeReceipt));

        var item = Assert.Single(receipt.Items);

        Assert.Equal("ARLA MELLANMJÖLK 1,5L", item.Description);
        Assert.Equal(2m, item.Quantity);
        Assert.Equal(Money.From(18.50m, "SEK"), item.UnitPrice);
        Assert.Equal(Money.From(37.00m, "SEK"), item.TotalPrice);
        Assert.Equal("7310865004703", item.ProductCode);
    }

    [Fact]
    public void A_line_with_no_description_is_not_a_line()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "Items": { "type": "array", "valueArray": [
                  { "type": "object", "valueObject": {
                    "TotalPrice": { "type": "currency",
                      "valueCurrency": { "amount": -10.00, "currencyCode": "SEK" } } } } ] } }
                """));

        Assert.Empty(receipt.Items);
    }

    [Fact]
    public void A_line_whose_price_had_no_currency_is_marked_for_review()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "Items": { "type": "array", "valueArray": [
                  { "type": "object", "confidence": 0.98, "valueObject": {
                    "Description": { "type": "string", "valueString": "KANELBULLE" },
                    "TotalPrice": { "type": "number", "valueNumber": 32.00 } } } ] } }
                """));

        var item = Assert.Single(receipt.Items);

        Assert.Equal(Money.From(32.00m, "SEK"), item.TotalPrice);
        Assert.Equal(AzureReceiptMapper.AssumedCurrencyConfidence, item.Confidence);
    }

    [Fact]
    public void A_quantity_keeps_three_decimal_places()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                """
                { "Items": { "type": "array", "valueArray": [
                  { "type": "object", "valueObject": {
                    "Description": { "type": "string", "valueString": "BANAN KRAV" },
                    "Quantity": { "type": "number", "valueNumber": 1.2405 } } } ] } }
                """));

        Assert.Equal(1.241m, Assert.Single(receipt.Items).Quantity);
    }

    [Fact]
    public void A_line_longer_than_its_columns_is_cut_down()
    {
        var receipt = Mapper.Map(
            AzureReadings.Of(
                $$"""
                  { "Items": { "type": "array", "valueArray": [
                    { "type": "object", "valueObject": {
                      "Description": { "type": "string", "valueString": "{{new string('x', 400)}}" },
                      "ProductCode": { "type": "string", "valueString": "{{new string('9', 150)}}" }
                      } } ] } }
                  """));

        var item = Assert.Single(receipt.Items);

        Assert.Equal(300, item.Description.Length);
        Assert.Equal(100, item.ProductCode!.Length);
    }

    [Fact]
    public void A_receipt_with_no_lines_has_an_empty_list()
    {
        var receipt = Mapper.Map(AzureReadings.Of(Currency("Total", 46.00, "SEK", 0.58)));

        Assert.Empty(receipt.Items);
    }

    private static string Currency(string name, double amount, string? code, double confidence)
    {
        var currency = code is null
            ? $$"""{ "amount": {{amount:R}} }"""
            : $$"""{ "amount": {{amount:R}}, "currencyCode": "{{code}}", "currencySymbol": "kr" }""";

        var printed = amount.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

        return $$"""
                 { "{{name}}": { "type": "currency", "valueCurrency": {{currency}},
                   "content": "{{printed}}", "confidence": {{confidence:R}} } }
                 """;
    }

    private static string TaxLine(string extra) =>
        $$"""
          { "TaxDetails": { "type": "array", "valueArray": [
            { "type": "object", "valueObject": {
              {{extra}}
              "Amount": { "type": "currency",
                "valueCurrency": { "amount": 13.82, "currencyCode": "SEK" } } } } ] } }
          """;

    private const string WholeReceipt =
        """
        {
          "MerchantName": { "type": "string", "valueString": "ICA Maxi Stormarknad Höganäs",
            "content": "ICA MAXI STORMARKNAD", "confidence": 0.985 },
          "MerchantAddress": { "type": "address", "valueAddress": {
              "houseNumber": "2", "road": "Väsbyvägen", "streetAddress": "Väsbyvägen 2",
              "postalCode": "263 62", "city": "Höganäs", "countryRegion": "SWE" },
            "content": "Väsbyvägen 2, 263 62 Höganäs", "confidence": 0.96 },
          "MerchantPhoneNumber": { "type": "phoneNumber", "valuePhoneNumber": "+46423377000",
            "content": "042-33 77 00", "confidence": 0.94 },
          "CountryRegion": { "type": "countryRegion", "valueCountryRegion": "SE",
            "content": "SVERIGE", "confidence": 0.9 },
          "TransactionDate": { "type": "date", "valueDate": "2026-06-30",
            "content": "2026-06-30", "confidence": 0.98 },
          "TransactionTime": { "type": "time", "valueTime": "17:42:00",
            "content": "17:42", "confidence": 0.96 },
          "Subtotal": { "type": "currency",
            "valueCurrency": { "amount": 189.42, "currencyCode": "SEK", "currencySymbol": "kr" },
            "content": "189,42", "confidence": 0.97 },
          "TotalTax": { "type": "currency",
            "valueCurrency": { "amount": 32.38, "currencyCode": "SEK", "currencySymbol": "kr" },
            "content": "32,38", "confidence": 0.97 },
          "Tip": { "type": "currency",
            "valueCurrency": { "amount": 4.00, "currencyCode": "SEK", "currencySymbol": "kr" },
            "content": "4,00", "confidence": 0.62 },
          "Total": { "type": "currency",
            "valueCurrency": { "amount": 221.80, "currencyCode": "SEK", "currencySymbol": "kr" },
            "content": "221,80", "confidence": 0.99 },
          "TaxDetails": { "type": "array", "valueArray": [
            { "type": "object", "confidence": 0.96, "valueObject": {
              "Rate": { "type": "number", "valueNumber": 12 },
              "Amount": { "type": "currency",
                "valueCurrency": { "amount": 13.82, "currencyCode": "SEK" } } } },
            { "type": "object", "confidence": 0.96, "valueObject": {
              "Rate": { "type": "string", "valueString": "25 %" },
              "Amount": { "type": "currency",
                "valueCurrency": { "amount": 18.56, "currencyCode": "SEK" } } } } ] },
          "Items": { "type": "array", "valueArray": [
            { "type": "object", "confidence": 0.98, "valueObject": {
              "Description": { "type": "string", "valueString": "ARLA MELLANMJÖLK 1,5L",
                "confidence": 0.98 },
              "Quantity": { "type": "number", "valueNumber": 2, "confidence": 0.97 },
              "Price": { "type": "currency",
                "valueCurrency": { "amount": 18.50, "currencyCode": "SEK" } },
              "TotalPrice": { "type": "currency",
                "valueCurrency": { "amount": 37.00, "currencyCode": "SEK" } },
              "ProductCode": { "type": "string", "valueString": "7310865004703" } } } ] }
        }
        """;

    private const string NoDocuments =
        """
        {
          "apiVersion": "2024-11-30", "modelId": "prebuilt-receipt",
          "stringIndexType": "utf16CodeUnit", "content": "", "pages": [], "documents": []
        }
        """;

    private const string TwoDocuments =
        """
        {
          "apiVersion": "2024-11-30", "modelId": "prebuilt-receipt",
          "stringIndexType": "utf16CodeUnit", "content": "", "pages": [],
          "documents": [
            { "docType": "receipt.retailMeal", "confidence": 0.2, "spans": [], "fields": {} },
            { "docType": "receipt.retailMeal", "confidence": 0.98, "spans": [], "fields": {
              "Total": { "type": "currency",
                "valueCurrency": { "amount": 221.80, "currencyCode": "SEK" } } } }
          ]
        }
        """;
}

internal static class AzureReadings
{
    public static AnalyzeResult From(string json) =>
        ModelReaderWriter.Read<AnalyzeResult>(BinaryData.FromString(json))
        ?? throw new InvalidOperationException("The reading did not deserialise.");

    public static AnalyzeResult Of(string fieldsJson) =>
        From(
            $$"""
              {
                "apiVersion": "2024-11-30",
                "modelId": "prebuilt-receipt",
                "stringIndexType": "utf16CodeUnit",
                "content": "",
                "pages": [],
                "documents": [
                  {
                    "docType": "receipt.retailMeal",
                    "boundingRegions": [],
                    "spans": [],
                    "confidence": 0.98,
                    "fields": {{fieldsJson}}
                  }
                ]
              }
              """);
}
