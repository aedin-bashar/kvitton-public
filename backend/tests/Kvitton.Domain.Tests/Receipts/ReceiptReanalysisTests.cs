using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptReanalysisTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 4)]
    public void Direct_reading_can_replace_four_machine_rows_with_two(bool direct, int expected)
    {
        var original = new ReceiptReading
        {
            Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK")),
            Items =
            [
                new(ReceiptItemValues.From("Orange", totalPrice: 24.61m), null),
                new(ReceiptItemValues.From("Coffee", totalPrice: 28.90m), null),
                new(ReceiptItemValues.From("Total", totalPrice: 53.41m), null),
                new(ReceiptItemValues.From("Paid Kontokort", totalPrice: 53.41m), null),
            ],
        };
        var receipt = Read(original);
        receipt.Confirm(Now);
        Assert.True(receipt.RequestReanalysis(Now, manual: true));
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(original with
        {
            HasDirectItemList = direct,
            Items = [original.Items[0], original.Items[1]],
        }, Now);
        receipt.CompleteExtraction(Now);
        Assert.Equal(expected, receipt.Items.Count);
        Assert.Equal(ReceiptStatus.Confirmed, receipt.Status);
    }

    [Fact]
    public void Revision_eight_can_supply_an_older_missing_total_once_without_losing_the_header()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), Now);
        receipt.Queue(Now);
        receipt.BeginProcessing(Now);
        var original = new ReceiptReading
        {
            Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("Testbutik")),
            TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 12, 20)),
        };
        receipt.RecordExtraction(original, Now);
        receipt.RecordAnalysisMetadata(6, false, Now);
        receipt.CompleteExtraction(Now);
        Assert.True(receipt.RequestReanalysis(Now));
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        {
            Total = ExtractedField<Money>.Extracted(Money.From(77, "SEK")),
        }, Now);
        receipt.RecordAnalysisMetadata(10, false, Now);
        receipt.CompleteExtraction(Now);
        Assert.Equal(original.Merchant, receipt.Merchant);
        Assert.Equal(original.TransactionDate, receipt.TransactionDate);
        Assert.Equal(77m, receipt.Total!.Value.Amount);
        Assert.False(receipt.RequestReanalysis(Now));
    }

    [Theory]
    [InlineData(ReceiptAnalysisIssues.MissingMerchant)]
    [InlineData(ReceiptAnalysisIssues.MissingDate)]
    [InlineData(ReceiptAnalysisIssues.MissingTotal)]
    [InlineData(ReceiptAnalysisIssues.LowConfidence)]
    [InlineData(ReceiptAnalysisIssues.InconsistentTotals)]
    [InlineData(ReceiptAnalysisIssues.ProviderWarning)]
    public void Only_an_older_problematic_unreviewed_reading_qualifies(ReceiptAnalysisIssues issue)
    {
        Assert.True(new ReceiptReanalysis(ReceiptStatus.NeedsReview, 1, 0, false, issue, Now).Eligible);
        Assert.False(new ReceiptReanalysis(ReceiptStatus.NeedsReview, 10, 0, false, issue, Now).Eligible);
        Assert.False(new ReceiptReanalysis(ReceiptStatus.NeedsReview, 0, 10, false, issue, Now).Eligible);
        Assert.False(new ReceiptReanalysis(ReceiptStatus.NeedsReview, 0, 0, true, issue, Now).Eligible);
        foreach (var status in Enum.GetValues<ReceiptStatus>().Where(s => s != ReceiptStatus.NeedsReview))
        {
            Assert.False(new ReceiptReanalysis(status, 0, 0, false, issue, Now).Eligible);
        }
    }

    [Fact]
    public void A_complete_reading_with_unknown_confidence_does_not_need_reanalysis()
    {
        var receipt = Read(new ReceiptReading
        {
            Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("Testbutik")),
            TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 7, 25)),
            Total = ExtractedField<Money>.Extracted(Money.From(0, "SEK")),
        });
        Assert.Equal(ReceiptAnalysisIssues.None, receipt.AnalysisIssues);
        Assert.False(receipt.Reanalysis.Eligible);
    }

    [Fact]
    public void Queue_failure_and_waiting_preserve_values_and_revision_allowance()
    {
        var receipt = Read(new ReceiptReading
        { Total = ExtractedField<Money>.Extracted(Money.From(174, "SEK")) });
        var old = receipt.Total;
        Assert.True(receipt.RequestReanalysis(Now.AddSeconds(1)));
        Assert.False(receipt.RequestReanalysis(Now.AddSeconds(2)));
        Assert.Equal(old, receipt.Total);
        receipt.WaitForQuota(ReceiptWaitingReason.UserMonthlyCapReached, Now.AddSeconds(3), Now.AddDays(1));
        Assert.False(receipt.Reanalysis.Eligible);
        Assert.Equal(old, receipt.Total);
        receipt.Requeue(Now.AddDays(1));
        receipt.BeginProcessing(Now.AddDays(1));
        receipt.Fail(ReceiptFailureReason.ProviderError, Now.AddDays(1));
        Assert.Equal(old, receipt.Total);
        Assert.Equal(10, receipt.RequestedAnalysisRevision);
        Assert.False(receipt.Reanalysis.Eligible);
    }

    [Fact]
    public void Confirmation_stays_protected_after_reopening()
    {
        var receipt = Read(new ReceiptReading());
        receipt.Confirm(Now);
        receipt.Reopen(Now);
        Assert.True(receipt.AnalysisProtectedByUser);
        Assert.False(receipt.RequestReanalysis(Now));
    }

    [Fact]
    public void Clearing_fields_and_removing_lines_is_a_protected_user_review()
    {
        var receipt = Read(new ReceiptReading
        { Items = [new(ReceiptItemValues.From("Item", totalPrice: 10), null)] });
        receipt.UpdateExtractedData(new ReceiptCorrections(), Now);
        Assert.Empty(receipt.Items);
        Assert.True(receipt.AnalysisProtectedByUser);
        Assert.False(receipt.RequestReanalysis(Now));
    }

    [Fact]
    public void A_new_reading_records_actual_revision_and_requires_review()
    {
        var receipt = Read(new ReceiptReading());
        Assert.True(receipt.RequestReanalysis(Now));
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        { Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("Orient Food"), 0.85m) }, Now);
        receipt.RecordAnalysisMetadata(10, true, Now);
        receipt.CompleteExtraction(Now);
        Assert.Equal(10, receipt.AnalysisRevision);
        Assert.Equal(Now, receipt.AnalyzedAtUtc);
        Assert.Contains("LowConfidence", receipt.Reanalysis.Reasons);
        Assert.Contains("ProviderWarning", receipt.Reanalysis.Reasons);
        Assert.False(receipt.Reanalysis.Eligible);
        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
    }

    [Fact]
    public void Automatic_categorization_does_not_claim_that_the_user_reviewed_machine_data()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), Now);
        receipt.Queue(Now);
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading(), Now);
        receipt.RecordAnalysisMetadata(0, false, Now);
        receipt.Categorize([], [], null, Now);
        receipt.CompleteExtraction(Now);
        Assert.False(receipt.AnalysisProtectedByUser);
        Assert.Null(receipt.ConfirmedAtUtc);
        Assert.True(receipt.Reanalysis.Eligible);
    }
    [Fact]
    public void Manual_reruns_preserve_confirmation_corrections_and_removed_rows()
    {
        var original = new ReceiptReading
        {
            Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("Wrong")),
            Total = ExtractedField<Money>.Extracted(Money.From(10, "SEK")),
            Items = [new(ReceiptItemValues.From("Item", totalPrice: 10), null)],
        };
        var receipt = Read(original);
        receipt.UpdateExtractedData(new ReceiptCorrections { Merchant = MerchantName.From("Willys") }, Now);
        receipt.Confirm(Now);
        var later = Now.AddHours(1);
        Assert.True(receipt.RequestReanalysis(later, manual: true));
        Assert.False(receipt.RequestReanalysis(later, manual: true));
        receipt.BeginProcessing(later);
        receipt.RecordExtraction(original, later);
        receipt.RecordAnalysisMetadata(ReceiptReanalysis.CurrentRevision, false, later);
        receipt.CompleteExtraction(later);
        Assert.Equal(ReceiptStatus.Confirmed, receipt.Status);
        Assert.Equal(Now, receipt.ConfirmedAtUtc);
        Assert.Equal(MerchantName.From("Willys"), receipt.Merchant!.Value);
        Assert.Null(receipt.Total);
        Assert.Empty(receipt.Items);
        Assert.False(receipt.RequestReanalysis(later));
        Assert.True(receipt.RequestReanalysis(later, manual: true));
    }

    [Theory]
    [InlineData(false, ReceiptStatus.NeedsReview)]
    [InlineData(true, ReceiptStatus.Confirmed)]
    public void A_failed_receipt_can_be_requested_again_only_manually(bool confirmed, ReceiptStatus expected)
    {
        var original = new ReceiptReading
        {
            Total = ExtractedField<Money>.Extracted(Money.From(10, "SEK")),
            Items = [new(ReceiptItemValues.From("Item", totalPrice: 10), null)],
        };
        var receipt = Read(original);
        if (confirmed)
        {
            receipt.Confirm(Now);
        }

        Assert.True(receipt.RequestReanalysis(Now, manual: true));
        receipt.BeginProcessing(Now);
        receipt.Fail(ReceiptFailureReason.InternalError, Now);

        Assert.False(receipt.RequestReanalysis(Now));
        Assert.True(receipt.RequestReanalysis(Now, manual: true));
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
        Assert.Null(receipt.FailureReason);
        Assert.Equal("Item", Assert.Single(receipt.Items).Description);

        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(original, Now);
        receipt.CompleteExtraction(Now);
        Assert.Equal(expected, receipt.Status);
    }

    [Fact]
    public void A_partial_retry_does_not_remove_existing_rows_or_purchase_time()
    {
        var receipt = Read(new ReceiptReading
        {
            TransactionTime = ExtractedField<TimeOnly>.Extracted(new TimeOnly(11, 53)),
            Total = ExtractedField<Money>.Extracted(Money.From(549, "SEK")),
            Items = [new(ReceiptItemValues.From("Stretch Grey", totalPrice: 549m), null)],
        });
        Assert.True(receipt.RequestReanalysis(Now));
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        {
            TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 7, 2)),
        }, Now);
        Assert.Equal("Stretch Grey", Assert.Single(receipt.Items).Description);
        Assert.Equal(new TimeOnly(11, 53), receipt.TransactionTime!.Value);
    }

    [Theory]
    [InlineData(false, 549, "Summer Stretch Grey")]
    [InlineData(true, 549, "Shirt")]
    [InlineData(false, 548, "Err,")]
    public void Manual_retry_refines_only_an_uncorrected_matching_fragment(bool edited, int price, string expected)
    {
        var original = new ReceiptReading
        {
            Total = ExtractedField<Money>.Extracted(Money.From(549, "SEK")),
            Items = [new(ReceiptItemValues.From("Err,", totalPrice: 549), null)],
        };
        var receipt = Read(original);
        var id = Assert.Single(receipt.Items).Id;
        if (edited)
        {
            receipt.UpdateExtractedData(new ReceiptCorrections
            {
                Total = 549,
                CurrencyCode = "SEK",
                Items = [new(id, ReceiptItemValues.From("Shirt", totalPrice: 549))],
            }, Now);
        }
        receipt.Confirm(Now);
        Assert.True(receipt.RequestReanalysis(Now, manual: true));
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(original with
        {
            Items = [new(ReceiptItemValues.From("Summer Stretch Grey", totalPrice: price), null)],
        }, Now);
        var item = Assert.Single(receipt.Items);
        Assert.Equal(id, item.Id);
        Assert.Equal(expected, item.Description);
        Assert.Equal(edited, item.WasUserCorrected);
    }

    [Theory]
    [InlineData("SEK", 30, "Coffee", 10, 20, false, true)]
    [InlineData("EUR", 30, "Coffee", 10, 20, false, false)]
    [InlineData("SEK", 31, "Coffee", 10, 21, false, false)]
    [InlineData("SEK", 30, "Coffee", 11, 19, false, false)]
    [InlineData("SEK", 30, "Coffee", 10, 18, false, false)]
    [InlineData("SEK", 30, "Soap", 10, 20, false, false)]
    [InlineData("SEK", 30, "Coffee", 10, 20, true, false)]
    public void Protected_basket_requires_matching_evidence(
        string currency, int total, string name, int price, int extra, bool edit, bool expands)
    {
        var receipt = Read(new ReceiptReading
        {
            Total = ExtractedField<Money>.Extracted(Money.From(30, "SEK")),
            Items = [new(ReceiptItemValues.From("COFFEE ?", totalPrice: 10), null)],
        });
        var id = Assert.Single(receipt.Items).Id;
        if (edit)
        {
            receipt.UpdateExtractedData(new ReceiptCorrections
            {
                Total = 30,
                CurrencyCode = "SEK",
                Items = [new(id, ReceiptItemValues.From("Coffee dark", totalPrice: 10))],
            }, Now);
        }
        receipt.Confirm(Now);
        Assert.True(receipt.RequestReanalysis(Now, manual: true));
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        {
            Total = ExtractedField<Money>.Extracted(Money.From(total, currency)),
            Items = [
                new(ReceiptItemValues.From(name, totalPrice: price), null),
                new(ReceiptItemValues.From("Milk", totalPrice: extra), null),
            ],
        }, Now);
        receipt.CompleteExtraction(Now);
        Assert.Equal(ReceiptStatus.Confirmed, receipt.Status);
        Assert.Equal(expands ? 2 : 1, receipt.Items.Count);
        Assert.Equal(id, receipt.Items[0].Id);
        Assert.Equal(edit ? "Coffee dark" : expands ? name : "COFFEE ?", receipt.Items[0].Description);
    }

    private static Receipt Read(ReceiptReading reading)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), Now);
        receipt.Queue(Now);
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(reading, Now);
        receipt.RecordAnalysisMetadata(0, false, Now);
        receipt.CompleteExtraction(Now);
        return receipt;
    }
}
