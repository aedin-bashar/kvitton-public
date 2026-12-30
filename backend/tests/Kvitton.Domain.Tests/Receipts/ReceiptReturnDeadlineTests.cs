using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptReturnDeadlineTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 7, 25, 9, 15, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ReadAt = UploadedAt.AddMinutes(1);

    private static readonly DateOnly PurchaseDate = new(2026, 7, 25);

    [Fact]
    public void No_deadline_is_invented_when_terms_are_unknown()
    {
        var receipt = Reviewed(withDate: true, days: null);
        Assert.Null(receipt.ReturnDeadlineDate);
        receipt.Confirm(ReadAt.AddMinutes(1));
        Assert.Null(receipt.ReturnDeadlineDate);
    }

    [Fact]
    public void Reanalysis_removes_an_unsupported_window_even_after_confirmation()
    {
        var receipt = Reviewed(withDate: true, days: 14);
        receipt.Confirm(ReadAt);
        Assert.Equal(PurchaseDate.AddDays(14), receipt.ReturnDeadlineDate);
        Assert.True(receipt.RequestReanalysis(ReadAt, manual: true));
        receipt.BeginProcessing(ReadAt);
        receipt.RecordExtraction(new ReceiptReading(), ReadAt);
        receipt.CompleteExtraction(ReadAt);
        Assert.Null(receipt.ReturnDeadlineDate);
    }

    [Fact]
    public void An_automatically_saved_receipt_has_a_return_deadline_without_review()
    {
        var receipt = Reviewed(withDate: true);

        Assert.Equal(PurchaseDate.AddDays(30), receipt.ReturnDeadlineDate);
        Assert.Null(receipt.ConfirmedAtUtc);
        Assert.False(receipt.AnalysisProtectedByUser);
    }

    [Fact]
    public void Confirming_sets_the_deadline_to_the_purchase_date_plus_the_printed_window()
    {
        var receipt = Reviewed(withDate: true);

        receipt.Confirm(ReadAt.AddMinutes(5));

        Assert.Equal(PurchaseDate.AddDays(30), receipt.ReturnDeadlineDate);
    }

    [Fact]
    public void A_confirmed_receipt_that_names_no_date_has_no_deadline_to_count_from()
    {
        var receipt = Reviewed(withDate: false);

        receipt.Confirm(ReadAt.AddMinutes(5));

        Assert.Equal(ReceiptStatus.Confirmed, receipt.Status);
        Assert.Null(receipt.ReturnDeadlineDate);
    }

    [Fact]
    public void Optional_review_and_reopening_preserve_the_return_deadline()
    {
        var receipt = Reviewed(withDate: true);

        receipt.Confirm(ReadAt.AddMinutes(5));
        Assert.Equal(PurchaseDate.AddDays(30), receipt.ReturnDeadlineDate);

        receipt.Reopen(ReadAt.AddMinutes(6));
        Assert.Equal(PurchaseDate.AddDays(30), receipt.ReturnDeadlineDate);

        receipt.Confirm(ReadAt.AddMinutes(7));
        Assert.Equal(PurchaseDate.AddDays(30), receipt.ReturnDeadlineDate);
    }

    [Fact]
    public void A_corrected_transaction_date_moves_the_deadline_with_it()
    {
        var receipt = Reviewed(withDate: true);
        var corrected = new DateOnly(2026, 7, 20);

        receipt.UpdateExtractedData(
            new ReceiptCorrections { TransactionDate = corrected },
            ReadAt.AddMinutes(2));
        Assert.Null(receipt.ConfirmedAtUtc);

        Assert.Equal(corrected.AddDays(30), receipt.ReturnDeadlineDate);
    }

    [Fact]
    public void A_valid_date_near_the_calendar_end_cannot_make_automatic_saving_fail()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);
        receipt.Queue(ReadAt);
        receipt.BeginProcessing(ReadAt);
        receipt.RecordExtraction(new ReceiptReading
        { ReturnWindowDays = 14, TransactionDate = ExtractedField<DateOnly>.Extracted(DateOnly.MaxValue) }, ReadAt);
        receipt.CompleteExtraction(ReadAt);
        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
        Assert.Null(receipt.ReturnDeadlineDate);
        receipt.Confirm(ReadAt);
        Assert.Null(receipt.ReturnDeadlineDate);
    }

    private static Receipt Reviewed(bool withDate, int? days = 30)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

        receipt.Queue(UploadedAt.AddSeconds(1));
        receipt.BeginProcessing(UploadedAt.AddSeconds(11));

        var reading = new ReceiptReading
        {
            ReturnWindowDays = days,
            Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK"), 0.979m, "53,41"),
            TransactionDate = withDate
                ? ExtractedField<DateOnly>.Extracted(PurchaseDate, 0.983m, "2026-07-25")
                : null,
        };

        receipt.RecordExtraction(reading, ReadAt);
        receipt.CompleteExtraction(ReadAt.AddSeconds(1));

        return receipt;
    }
}
