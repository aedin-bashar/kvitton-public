using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptFilingTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 7, 25, 9, 15, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ReadAt = UploadedAt.AddMinutes(1);

    private static readonly DateTimeOffset ReviewedAt = UploadedAt.AddMinutes(9);

    [Fact]
    public void A_receipt_that_has_just_been_read_is_filed_under_nothing()
    {
        var receipt = Read();

        Assert.Null(receipt.MerchantId);
    }

    [Fact]
    public void Filing_a_receipt_stores_the_merchant_and_stamps_the_receipt()
    {
        var receipt = Read();
        var merchant = Willys();

        receipt.FileUnder(merchant, ReadAt.AddSeconds(1));

        Assert.Equal(merchant.Id, receipt.MerchantId);
        Assert.Equal(ReadAt.AddSeconds(1), receipt.UpdatedAtUtc);
    }

    [Fact]
    public void Filing_keeps_the_id_and_not_the_merchant()
    {
        var receipt = Read();

        receipt.FileUnder(Willys(), ReadAt);

        Assert.Equal("WILLY:S", receipt.Merchant!.Value.Value);
        Assert.NotNull(receipt.MerchantId);
    }

    [Fact]
    public void A_merchant_the_receipt_does_not_name_is_refused()
    {
        var receipt = Read();
        var somebodyElse = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), ReadAt);

        Assert.Throws<ArgumentException>(() => receipt.FileUnder(somebodyElse, ReadAt));
        Assert.Null(receipt.MerchantId);
    }

    [Fact]
    public void A_receipt_that_names_no_shop_cannot_be_filed_under_one()
    {
        var receipt = InStatus(ReceiptStatus.Processing);

        receipt.RecordExtraction(new ReceiptReading(), ReadAt);

        Assert.Throws<ArgumentException>(() => receipt.FileUnder(Willys(), ReadAt));
    }

    [Fact]
    public void A_merchant_is_required()
    {
        var receipt = Read();

        Assert.Throws<ArgumentNullException>(() => receipt.FileUnder(null!, ReadAt));
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.Failed)]
    public void A_receipt_that_has_not_been_read_cannot_be_filed(ReceiptStatus status)
    {
        var receipt = InStatus(status);

        Assert.Throws<InvalidReceiptOperationException>(() => receipt.FileUnder(Willys(), ReadAt));
    }

    [Fact]
    public void A_confirmed_receipt_cannot_be_moved_to_another_shop()
    {
        var receipt = Read();

        receipt.CompleteExtraction(ReadAt.AddSeconds(1));
        receipt.Confirm(ReviewedAt);

        Assert.Throws<InvalidReceiptOperationException>(
            () => receipt.FileUnder(Willys(), ReviewedAt));
    }

    [Fact]
    public void A_receipt_in_review_can_be_filed()
    {
        var receipt = Read();

        receipt.CompleteExtraction(ReadAt.AddSeconds(1));
        receipt.FileUnder(Willys(), ReviewedAt);

        Assert.NotNull(receipt.MerchantId);
    }

    [Fact]
    public void Correcting_the_merchant_to_another_shop_unfiles_the_receipt()
    {
        var receipt = Reviewed();

        receipt.UpdateExtractedData(
            new ReceiptCorrections { Merchant = MerchantName.From("ICA Maxi") },
            ReviewedAt);

        Assert.Null(receipt.MerchantId);
    }

    [Fact]
    public void Correcting_the_spelling_of_the_same_shop_keeps_the_filing()
    {
        var receipt = Reviewed();
        var filedUnder = receipt.MerchantId;

        receipt.UpdateExtractedData(
            new ReceiptCorrections { Merchant = MerchantName.From("Willy:s") },
            ReviewedAt);

        Assert.Equal(filedUnder, receipt.MerchantId);
        Assert.Equal("Willy:s", receipt.Merchant!.Value.Value);
    }

    [Fact]
    public void Clearing_the_merchant_unfiles_the_receipt()
    {
        var receipt = Reviewed();

        receipt.UpdateExtractedData(new ReceiptCorrections(), ReviewedAt);

        Assert.Null(receipt.Merchant);
        Assert.Null(receipt.MerchantId);
    }

    [Fact]
    public void Correcting_something_else_leaves_the_filing_alone()
    {
        var receipt = Reviewed();
        var filedUnder = receipt.MerchantId;

        receipt.UpdateExtractedData(
            new ReceiptCorrections
            {
                Merchant = receipt.Merchant!.Value,
                CurrencyCode = "SEK",
                Total = 61.00m,
            },
            ReviewedAt);

        Assert.Equal(filedUnder, receipt.MerchantId);
    }

    [Fact]
    public void A_second_reading_of_the_same_shop_keeps_the_filing()
    {
        var receipt = Read();

        receipt.FileUnder(Willys(), ReadAt);
        var filedUnder = receipt.MerchantId;

        receipt.RecordExtraction(WillysReading(), ReadAt.AddMinutes(20));

        Assert.Equal(filedUnder, receipt.MerchantId);
    }

    [Fact]
    public void A_second_reading_of_a_different_shop_unfiles_the_receipt()
    {
        var receipt = Read();

        receipt.FileUnder(Willys(), ReadAt);

        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From("ICA Maxi"),
                    0.94m),
            },
            ReadAt.AddMinutes(20));

        Assert.Null(receipt.MerchantId);
    }

    [Fact]
    public void A_reading_that_found_no_shop_unfiles_the_receipt()
    {
        var receipt = Read();

        receipt.FileUnder(Willys(), ReadAt);

        receipt.RecordExtraction(new ReceiptReading(), ReadAt.AddMinutes(20));

        Assert.Null(receipt.MerchantId);
    }

    [Fact]
    public void A_corrected_receipt_can_be_filed_again()
    {
        var receipt = Reviewed();

        receipt.UpdateExtractedData(
            new ReceiptCorrections { Merchant = MerchantName.From("ICA Maxi") },
            ReviewedAt);

        var ica = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), ReviewedAt);

        receipt.FileUnder(ica, ReviewedAt);

        Assert.Equal(ica.Id, receipt.MerchantId);
    }

    private static Merchant Willys() =>
        Merchant.FirstSeen(MerchantName.From("WILLY:S"), UploadedAt);

    private static ReceiptReading WillysReading() => new()
    {
        Merchant = ExtractedField<MerchantName>.Extracted(
            MerchantName.From("WILLY:S"),
            0.971m,
            "WILLY:S"),
        Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK"), 0.979m, "53,41"),
    };

    private static Receipt Read()
    {
        var receipt = InStatus(ReceiptStatus.Processing);

        receipt.RecordExtraction(WillysReading(), ReadAt);

        return receipt;
    }

    private static Receipt Reviewed()
    {
        var receipt = Read();

        receipt.FileUnder(Willys(), ReadAt);
        receipt.CompleteExtraction(ReadAt.AddSeconds(1));

        return receipt;
    }

    private static Receipt InStatus(ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

        if (status is ReceiptStatus.Uploaded)
        {
            return receipt;
        }

        receipt.Queue(UploadedAt.AddSeconds(1));

        switch (status)
        {
            case ReceiptStatus.Queued:
                return receipt;

            case ReceiptStatus.WaitingForQuota:
                receipt.WaitForQuota(
                    ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                    UploadedAt.AddSeconds(11),
                    null);
                return receipt;

            default:
                receipt.BeginProcessing(UploadedAt.AddSeconds(11));
                break;
        }

        if (status is ReceiptStatus.Failed)
        {
            receipt.Fail(ReceiptFailureReason.ProviderError, UploadedAt.AddSeconds(14));
        }

        return receipt;
    }
}
