using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class DocumentAIReceiptMapperTests
{
    private static readonly DocumentAIReceiptMapper Mapper = new();

    [Fact]
    public void Direct_rows_keep_their_prices_without_header_amounts()
    {
        var extraction = Mapper.Map(new DocumentAIResponse
        {
            Metadata = new DocumentAIMetadata { AnalysisRevision = 13, OcrProvider = "qwen-vision" },
            Items = [new DocumentAILineItem { Description = "Coffee", TotalPrice = 28.90m }],
        });
        var reading = Application.Receipts.ReceiptReadings.From(extraction);
        Assert.Equal("SEK", reading.ItemCurrencyCode);
        Assert.Equal(28.90m, Assert.Single(reading.Items).Values.TotalPrice);
    }

    [Theory]
    [InlineData(12, "qwen-vision", false)]
    [InlineData(13, "qwen-vision", true)]
    [InlineData(14, "glm-ocr", true)]
    [InlineData(15, "glm-ocr", true)]
    [InlineData(13, "tesseract", false)]
    [InlineData(15, "tesseract", false)]
    public void Direct_item_list_requires_a_direct_vision_result(int revision, string provider, bool direct)
    {
        var extraction = Mapper.Map(new DocumentAIResponse
        {
            Metadata = new DocumentAIMetadata { AnalysisRevision = revision, OcrProvider = provider },
        });
        Assert.Equal(direct, Application.Receipts.ReceiptReadings.From(extraction).HasDirectItemList);
    }

    [Theory]
    [InlineData("glm-ocr")]
    [InlineData("qwen-vision")]
    public void Manual_reanalysis_replaces_the_items_of_a_confirmed_receipt(string provider)
    {
        var now = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), now);
        receipt.Queue(now);
        receipt.BeginProcessing(now);
        receipt.RecordExtraction(Reading("Old Shop", 99m, ("Wrong row", 60m), ("Total", 39m), ("Card", 99m)), now);
        receipt.CompleteExtraction(now);
        receipt.Confirm(now);
        Assert.True(receipt.RequestReanalysis(now, manual: true));
        receipt.BeginProcessing(now);

        receipt.RecordExtraction(Reading("New Shop", 154m, ("Soup", 119m), ("Coffee", 35m)), now);
        receipt.CompleteExtraction(now);

        Assert.Equal("New Shop", receipt.Merchant!.Value.Value);
        Assert.Equal(154m, receipt.Total!.Value.Amount);
        Assert.Equal(["Soup", "Coffee"], receipt.Items.OrderBy(item => item.SortOrder).Select(item => item.Description));
        Assert.Equal(ReceiptStatus.Confirmed, receipt.Status);

        ReceiptReading Reading(string shop, decimal total, params (string Name, decimal Price)[] items) =>
            Application.Receipts.ReceiptReadings.From(Mapper.Map(new DocumentAIResponse
            {
                Metadata = new DocumentAIMetadata { AnalysisRevision = 15, OcrProvider = provider },
                Supplier = new DocumentAISupplier { Name = shop },
                Total = total,
                Items = [.. items.Select(item => new DocumentAILineItem { Description = item.Name, TotalPrice = item.Price })],
            }));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Inget Öppet Köp Eller Bytesrätt Gäller\nKYL, FRYS OCH KÖTTDISKEN", null)]
    [InlineData("Öppet köp 30 dagar\nGäller ej kylvaror", null)]
    [InlineData("Ej\n14 dagars öppet köp", null)]
    [InlineData("Öppet köp 14 dagar\n30 dagars öppet köp", null)]
    [InlineData("Öppet köp 0 dagar", null)]
    [InlineData("Öppet köp 14 dagar på kläder", null)]
    [InlineData("Bytesrätt 30 dagar", null)]
    [InlineData("**** 1234\nÖPPET KÖP 14 DAGAR", 14)]
    [InlineData("30 dagars öppet köp", 30)]
    [InlineData("Öppet köp gäller i 21 dagar.", 21)]
    [InlineData("Öppet 09-18\nÖppet   köp:14 dagar", 14)]
    public void Only_explicit_return_periods_reach_the_receipt(string? text, int? expected)
    {
        var extraction = Mapper.Map(new DocumentAIResponse { RawText = text });
        Assert.Equal(expected, Application.Receipts.ReceiptReadings.From(extraction).ReturnWindowDays);
    }

    [Theory]
    [InlineData("Supplier address could not be determined.", false)]
    [InlineData("Supplier organization number could not be determined.", false)]
    [InlineData("Document time could not be determined.", false)]
    [InlineData("Currency could not be determined.", false)]
    [InlineData("Subtotal could not be determined.", false)]
    [InlineData("Tax could not be determined.", false)]
    [InlineData("Conflicting dates could not be resolved.", true)]
    [InlineData("Total could not be determined.", true)]
    [InlineData("One or more item prices could not be determined.", true)]
    [InlineData("Receipt items could not be reconciled with the total.", true)]
    public void Revision_and_relevant_warnings_are_mapped_without_raw_text(string warning, bool relevant)
    {
        var receipt = Mapper.Map(new DocumentAIResponse
        { Metadata = new DocumentAIMetadata { AnalysisRevision = 2 }, Warnings = [warning] });
        Assert.Equal(2, receipt.AnalysisRevision);
        Assert.Equal(relevant, receipt.HasAnalysisWarnings);
    }

    [Fact]
    public void A_complete_receipt_maps_into_kvittons_existing_model()
    {
        var receipt = Mapper.Map(new DocumentAIResponse
        {
            DocumentType = "receipt",
            Supplier = new DocumentAISupplier
            {
                Name = " ICA Maxi ",
                OrganizationNumber = "556000-0000",
                Address = "Väsbyvägen 2, 263 62 Höganäs",
            },
            Date = new DateOnly(2026, 9, 27),
            Time = new TimeOnly(10, 7, 46),
            Currency = "sek",
            Subtotal = 100.004m,
            Tax = 12.005m,
            Total = 112.009m,
            Items =
            [
                new DocumentAILineItem
                {
                    Description = " Mjölk ",
                    Quantity = 1.2345m,
                    UnitPrice = 17.995m,
                    TotalPrice = 17.995m,
                },
            ],
            RawText = "sensitive full OCR text",
            Warnings = ["review something"],
        });

        Assert.Equal("ICA Maxi", receipt.Merchant!.Value.Value);
        Assert.Equal(" ICA Maxi ".Trim(), receipt.Merchant.OriginalText);
        Assert.Null(receipt.Merchant.Confidence);
        Assert.Equal("Väsbyvägen 2, 263 62 Höganäs", receipt.MerchantAddress!.StreetAddress);
        Assert.Null(receipt.MerchantAddress.PostalCode);
        Assert.Equal(new DateOnly(2026, 9, 27), receipt.TransactionDate!.Value);
        Assert.Equal(Money.From(100.00m, "SEK"), receipt.Subtotal!.Value);
        Assert.Equal(Money.From(12.01m, "SEK"), receipt.TotalTax!.Value);
        Assert.Equal(Money.From(112.01m, "SEK"), receipt.Total!.Value);

        var item = Assert.Single(receipt.Items);
        Assert.Equal("Mjölk", item.Description);
        Assert.Equal(1.235m, item.Quantity);
        Assert.Equal(Money.From(18.00m, "SEK"), item.UnitPrice);
        Assert.Equal(Money.From(18.00m, "SEK"), item.TotalPrice);
        Assert.Null(item.Confidence);

        Assert.Null(receipt.MerchantPhoneNumber);
        Assert.Equal(new TimeOnly(10, 7, 46), receipt.TransactionTime!.Value);
        Assert.Equal("10:07:46", receipt.TransactionTime.OriginalText);
        Assert.Null(receipt.TransactionTime.Confidence);
        Assert.Null(receipt.Tip);
        Assert.Empty(receipt.TaxDetails);
    }

    [Fact]
    public void Missing_fields_are_normal_and_missing_currency_uses_sek_without_confidence()
    {
        var receipt = Mapper.Map(new DocumentAIResponse
        {
            DocumentType = "receipt",
            Total = 42m,
        });

        Assert.Null(receipt.Merchant);
        Assert.Null(receipt.TransactionDate);
        Assert.Null(receipt.TransactionTime);
        Assert.Equal(Money.From(42m, "SEK"), receipt.Total!.Value);
        Assert.Null(receipt.Total.Confidence);
        Assert.Empty(receipt.Items);
    }

    [Fact]
    public void Invalid_and_oversized_values_are_safely_omitted_or_bounded()
    {
        var receipt = Mapper.Map(new DocumentAIResponse
        {
            Supplier = new DocumentAISupplier
            {
                Name = "***",
                Address = new string('A', MerchantAddressLength + 10),
            },
            Currency = "not-a-currency",
            Total = decimal.MaxValue,
            Items =
            [
                new DocumentAILineItem { Description = "   " },
                new DocumentAILineItem
                {
                    Description = new string('X', ReceiptItemValues.MaxDescriptionLength + 10),
                    Quantity = decimal.MaxValue,
                    TotalPrice = 1m,
                },
            ],
        });

        Assert.Null(receipt.Merchant);
        Assert.Equal(MerchantAddressLength, receipt.MerchantAddress!.StreetAddress!.Length);
        Assert.Null(receipt.Total);

        var item = Assert.Single(receipt.Items);
        Assert.Equal(ReceiptItemValues.MaxDescriptionLength, item.Description.Length);
        Assert.Null(item.Quantity);
        Assert.Equal(Money.From(1m, "SEK"), item.TotalPrice);
    }

    [Fact]
    public void Raw_text_warnings_and_invoice_only_fields_have_no_kvitton_target()
    {
        var receipt = Mapper.Map(new DocumentAIResponse
        {
            DocumentType = "invoice",
            Source = new DocumentAISource { Filename = "private-name.png", PageCount = 1 },
            Customer = new DocumentAICustomer { Name = "private customer" },
            DocumentNumber = "private invoice number",
            Payment = new DocumentAIPayment { OcrNumber = "private OCR number" },
            RawText = "private document text",
            Warnings = ["private warning"],
            Metadata = new DocumentAIMetadata
            {
                OcrProvider = "tesseract",
                ParserVersion = "0.1",
            },
        });

        Assert.Null(receipt.Merchant);
        Assert.Null(receipt.Total);
        Assert.Empty(receipt.Items);
    }

    private const int MerchantAddressLength = 400;
}
