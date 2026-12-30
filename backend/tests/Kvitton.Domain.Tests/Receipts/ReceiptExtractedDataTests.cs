using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptExtractedDataTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 7, 25, 9, 15, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ReadAt = UploadedAt.AddMinutes(1);

    private static readonly DateTimeOffset ReviewedAt = UploadedAt.AddMinutes(9);

    private static readonly DateOnly PurchaseDate = new(2026, 7, 25);

    [Fact]
    public void A_new_receipt_says_nothing_about_what_was_bought()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

        Assert.Null(receipt.Merchant);
        Assert.Null(receipt.TransactionDate);
        Assert.Null(receipt.TransactionTime);
        Assert.Null(receipt.Subtotal);
        Assert.Null(receipt.TotalTax);
        Assert.Null(receipt.Tip);
        Assert.Null(receipt.Total);
        Assert.Null(receipt.CurrencyCode);
        Assert.Empty(receipt.Items);
        Assert.Empty(receipt.VatBreakdown);
        Assert.False(receipt.IsBusinessExpense);
    }

    [Fact]
    public void A_reading_is_stored_whole_with_its_confidences()
    {
        var receipt = Processing();

        receipt.RecordExtraction(WillysReading(), ReadAt);

        Assert.Equal("WILLY:S", receipt.Merchant!.Value.Value);
        Assert.Equal(0.971m, receipt.Merchant.Confidence);
        Assert.Equal("WILLY:S", receipt.Merchant.OriginalText);
        Assert.False(receipt.Merchant.WasUserCorrected);

        Assert.Equal(PurchaseDate, receipt.TransactionDate!.Value);
        Assert.Equal(0.983m, receipt.TransactionDate.Confidence);

        Assert.Equal(new TimeOnly(11, 16), receipt.TransactionTime!.Value);

        Assert.Equal(Money.From(53.41m, "SEK"), receipt.Total!.Value);
        Assert.Equal(0.979m, receipt.Total.Confidence);

        Assert.Equal(Money.From(3.03m, "SEK"), receipt.TotalTax!.Value);

        Assert.Equal("SEK", receipt.CurrencyCode);
    }

    [Fact]
    public void Nothing_a_provider_read_is_marked_as_corrected()
    {
        var receipt = Processing();

        receipt.RecordExtraction(WillysReading(), ReadAt);

        Assert.False(receipt.Merchant!.WasUserCorrected);
        Assert.False(receipt.TransactionDate!.WasUserCorrected);
        Assert.False(receipt.TransactionTime!.WasUserCorrected);
        Assert.False(receipt.TotalTax!.WasUserCorrected);
        Assert.False(receipt.Total!.WasUserCorrected);
        Assert.All(receipt.Items, item => Assert.False(item.WasUserCorrected));
    }

    [Fact]
    public void The_lines_keep_the_order_they_were_printed_in()
    {
        var receipt = Processing();

        receipt.RecordExtraction(WillysReading(), ReadAt);

        Assert.Collection(
            receipt.Items,
            first =>
            {
                Assert.Equal("BANAN", first.Description);
                Assert.Equal(0, first.SortOrder);
            },
            second =>
            {
                Assert.Equal("ÄGG FRIGÅENDE 12P", second.Description);
                Assert.Equal(1, second.SortOrder);
            });
    }

    [Fact]
    public void A_reading_stores_the_vat_breakdown_the_provider_gave()
    {
        var receipt = Processing();

        receipt.RecordExtraction(WillysReading(), ReadAt);

        var line = Assert.Single(receipt.VatBreakdown);

        Assert.Equal(6.00m, line.Rate);
        Assert.Equal(3.03m, line.Amount);
        Assert.Equal(0.965m, line.Confidence);
    }

    [Fact]
    public void A_second_reading_replaces_the_vat_breakdown()
    {
        var receipt = Processing();

        receipt.RecordExtraction(WillysReading(), ReadAt);
        receipt.RecoverToQueue(ReadAt.AddMinutes(1));
        receipt.BeginProcessing(ReadAt.AddMinutes(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Total = ExtractedField<Money>.Extracted(Money.From(230.40m, "SEK")),
                VatBreakdown =
                [
                    VatBreakdown.From(12.00m, 13.82m, 0.9m),
                    VatBreakdown.From(25.00m, 18.56m, 0.9m),
                ],
            },
            ReadAt.AddMinutes(3));

        Assert.Equal([12.00m, 25.00m], receipt.VatBreakdown.Select(line => line.Rate));
    }

    [Fact]
    public void A_reading_with_no_fields_at_all_is_normal_and_stores_nothing()
    {
        var receipt = Processing();

        receipt.RecordExtraction(new ReceiptReading(), ReadAt);

        Assert.Null(receipt.Total);
        Assert.Null(receipt.CurrencyCode);
        Assert.Empty(receipt.Items);
        Assert.Equal(ReceiptStatus.Processing, receipt.Status);
    }

    [Fact]
    public void A_second_reading_replaces_the_first_rather_than_merging_with_it()
    {
        var receipt = Processing();

        receipt.RecordExtraction(WillysReading(), ReadAt);
        receipt.RecoverToQueue(ReadAt.AddMinutes(1));
        receipt.BeginProcessing(ReadAt.AddMinutes(2));
        receipt.RecordExtraction(
            new ReceiptReading { Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK")) },
            ReadAt.AddMinutes(3));

        Assert.Null(receipt.Merchant);
        Assert.Null(receipt.TransactionDate);
        Assert.Empty(receipt.Items);
        Assert.Equal(Money.From(53.41m, "SEK"), receipt.Total!.Value);
    }

    [Fact]
    public void A_reading_moves_the_receipt_s_updated_stamp_without_moving_its_status()
    {
        var receipt = Processing();

        receipt.RecordExtraction(WillysReading(), ReadAt);

        Assert.Equal(ReceiptStatus.Processing, receipt.Status);
        Assert.Equal(ReadAt, receipt.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public void Only_a_receipt_being_processed_can_be_given_a_reading(ReceiptStatus status)
    {
        var receipt = InStatus(status);

        var thrown = Assert.Throws<InvalidReceiptOperationException>(
            () => receipt.RecordExtraction(WillysReading(), ReadAt));

        Assert.Equal(status, thrown.Status);
        Assert.Equal(nameof(Receipt.RecordExtraction), thrown.Operation);
    }

    [Fact]
    public void A_reading_whose_amounts_disagree_on_a_currency_is_refused()
    {
        var receipt = Processing();

        var reading = new ReceiptReading
        {
            Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK")),
            Subtotal = ExtractedField<Money>.Extracted(Money.From(50.38m, "EUR")),
        };

        Assert.Throws<CurrencyMismatchException>(() => receipt.RecordExtraction(reading, ReadAt));
    }

    [Fact]
    public void A_field_sent_back_unchanged_is_not_a_correction()
    {
        var receipt = Reviewed();

        receipt.UpdateExtractedData(SameAsRead(receipt), ReviewedAt);

        Assert.False(receipt.Merchant!.WasUserCorrected);
        Assert.Equal(0.971m, receipt.Merchant.Confidence);
        Assert.False(receipt.Total!.WasUserCorrected);
        Assert.False(receipt.TransactionDate!.WasUserCorrected);
        Assert.All(receipt.Items, item => Assert.False(item.WasUserCorrected));
    }

    [Fact]
    public void A_changed_field_is_marked_and_keeps_what_the_provider_said()
    {
        var receipt = Reviewed();

        var corrections = SameAsRead(receipt) with { Merchant = MerchantName.From("Willys Katrinelund") };

        receipt.UpdateExtractedData(corrections, ReviewedAt);

        Assert.Equal("Willys Katrinelund", receipt.Merchant!.Value.Value);
        Assert.True(receipt.Merchant.WasUserCorrected);

        Assert.Equal(0.971m, receipt.Merchant.Confidence);
        Assert.Equal("WILLY:S", receipt.Merchant.OriginalText);
    }

    [Fact]
    public void A_field_the_provider_never_read_and_the_user_types_is_marked_as_theirs()
    {
        var receipt = Reviewed();

        Assert.Null(receipt.Subtotal);

        receipt.UpdateExtractedData(SameAsRead(receipt) with { Subtotal = 50.38m }, ReviewedAt);

        Assert.Equal(Money.From(50.38m, "SEK"), receipt.Subtotal!.Value);
        Assert.True(receipt.Subtotal.WasUserCorrected);
        Assert.Null(receipt.Subtotal.Confidence);
        Assert.Null(receipt.Subtotal.OriginalText);
    }

    [Fact]
    public void A_field_left_out_of_the_correction_is_cleared()
    {
        var receipt = Reviewed();

        receipt.UpdateExtractedData(SameAsRead(receipt) with { TransactionTime = null }, ReviewedAt);

        Assert.Null(receipt.TransactionTime);
        Assert.NotNull(receipt.TransactionDate);
    }

    [Fact]
    public void Correcting_a_line_marks_that_line_and_leaves_the_others_alone()
    {
        var receipt = Reviewed();

        var corrections = SameAsRead(receipt);
        var items = corrections.Items.ToList();

        items[0] = new ReceiptItemCorrection(
            items[0].Id,
            ReceiptItemValues.From("BANAN EKO", quantity: 1.24m, totalPrice: 14.90m));

        receipt.UpdateExtractedData(corrections with { Items = items }, ReviewedAt);

        Assert.Equal("BANAN EKO", receipt.Items[0].Description);
        Assert.True(receipt.Items[0].WasUserCorrected);
        Assert.False(receipt.Items[1].WasUserCorrected);

        Assert.Equal(items[0].Id, receipt.Items[0].Id);
        Assert.Equal(0.94m, receipt.Items[0].Confidence);
    }

    [Fact]
    public void A_line_added_during_review_is_the_user_s_and_has_no_confidence()
    {
        var receipt = Reviewed();

        var items = receipt.Items
            .Select(item => new ReceiptItemCorrection(item.Id, item.Values))
            .Append(new ReceiptItemCorrection(null, ReceiptItemValues.From("PANT 2,00")))
            .ToList();

        receipt.UpdateExtractedData(SameAsRead(receipt) with { Items = items }, ReviewedAt);

        var added = Assert.Single(receipt.Items, item => item.Description == "PANT 2,00");

        Assert.True(added.WasUserCorrected);
        Assert.Null(added.Confidence);
        Assert.Equal(2, added.SortOrder);
    }

    [Fact]
    public void A_line_left_out_of_the_correction_is_removed_and_the_rest_close_up()
    {
        var receipt = Reviewed();

        var items = receipt.Items
            .Skip(1)
            .Select(item => new ReceiptItemCorrection(item.Id, item.Values))
            .ToList();

        receipt.UpdateExtractedData(SameAsRead(receipt) with { Items = items }, ReviewedAt);

        var remaining = Assert.Single(receipt.Items);

        Assert.Equal("ÄGG FRIGÅENDE 12P", remaining.Description);
        Assert.Equal(0, remaining.SortOrder);

        Assert.False(remaining.WasUserCorrected);
    }

    [Fact]
    public void Reordering_the_lines_is_not_correcting_them()
    {
        var receipt = Reviewed();

        var items = receipt.Items
            .Reverse()
            .Select(item => new ReceiptItemCorrection(item.Id, item.Values))
            .ToList();

        receipt.UpdateExtractedData(SameAsRead(receipt) with { Items = items }, ReviewedAt);

        Assert.Equal("ÄGG FRIGÅENDE 12P", receipt.Items[0].Description);
        Assert.Equal(0, receipt.Items[0].SortOrder);
        Assert.All(receipt.Items, item => Assert.False(item.WasUserCorrected));
    }

    [Fact]
    public void A_line_id_the_receipt_does_not_have_is_refused()
    {
        var receipt = Reviewed();

        var corrections = SameAsRead(receipt) with
        {
            Items = [new ReceiptItemCorrection(Guid.NewGuid(), ReceiptItemValues.From("BANAN"))],
        };

        Assert.Throws<ArgumentException>(() => receipt.UpdateExtractedData(corrections, ReviewedAt));
    }

    [Fact]
    public void A_line_named_twice_is_refused()
    {
        var receipt = Reviewed();
        var existing = receipt.Items[0];

        var corrections = SameAsRead(receipt) with
        {
            Items =
            [
                new ReceiptItemCorrection(existing.Id, existing.Values),
                new ReceiptItemCorrection(existing.Id, existing.Values),
            ],
        };

        Assert.Throws<ArgumentException>(() => receipt.UpdateExtractedData(corrections, ReviewedAt));
    }

    [Fact]
    public void An_amount_with_no_currency_is_refused()
    {
        var receipt = Reviewed();

        var corrections = new ReceiptCorrections { Total = 53.41m, CurrencyCode = null };

        Assert.Throws<ArgumentException>(() => receipt.UpdateExtractedData(corrections, ReviewedAt));
    }

    [Fact]
    public void A_currency_with_no_amounts_is_dropped_rather_than_refused()
    {
        var receipt = Reviewed();

        receipt.UpdateExtractedData(new ReceiptCorrections { CurrencyCode = "SEK" }, ReviewedAt);

        Assert.Null(receipt.CurrencyCode);
        Assert.Null(receipt.Total);
    }

    [Fact]
    public void Changing_the_currency_re_denominates_the_amounts_and_counts_as_a_correction()
    {
        var receipt = Reviewed();

        receipt.UpdateExtractedData(SameAsRead(receipt) with { CurrencyCode = "EUR" }, ReviewedAt);

        Assert.Equal("EUR", receipt.CurrencyCode);
        Assert.Equal(Money.From(53.41m, "EUR"), receipt.Total!.Value);

        Assert.True(receipt.Total.WasUserCorrected);
    }

    [Fact]
    public void Correcting_a_receipt_leaves_the_vat_breakdown_alone()
    {
        var receipt = Reviewed();

        Assert.Single(receipt.VatBreakdown);

        receipt.UpdateExtractedData(SameAsRead(receipt) with { TotalTax = 4.00m }, ReviewedAt);

        var line = Assert.Single(receipt.VatBreakdown);
        Assert.Equal(3.03m, line.Amount);
    }

    [Fact]
    public void A_correction_moves_the_updated_stamp_and_leaves_the_status_alone()
    {
        var receipt = Reviewed();

        receipt.UpdateExtractedData(SameAsRead(receipt), ReviewedAt);

        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
        Assert.Equal(ReviewedAt, receipt.UpdatedAtUtc);
        Assert.Null(receipt.ConfirmedAtUtc);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.Failed)]
    public void Only_a_saved_receipt_can_be_corrected(ReceiptStatus status)
    {
        var receipt = InStatus(status);

        var thrown = Assert.Throws<InvalidReceiptOperationException>(
            () => receipt.UpdateExtractedData(new ReceiptCorrections(), ReviewedAt));

        Assert.Equal(status, thrown.Status);
        Assert.Equal(nameof(Receipt.UpdateExtractedData), thrown.Operation);
    }

    private static ReceiptReading WillysReading() => new()
    {
        Merchant = ExtractedField<MerchantName>.Extracted(
            MerchantName.From("WILLY:S"),
            0.971m,
            "WILLY:S"),
        TransactionDate = ExtractedField<DateOnly>.Extracted(PurchaseDate, 0.983m, "2026-07-25"),
        TransactionTime = ExtractedField<TimeOnly>.Extracted(new TimeOnly(11, 16), 0.955m, "11:16"),
        TotalTax = ExtractedField<Money>.Extracted(Money.From(3.03m, "SEK"), 0.965m, "3,03"),
        Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK"), 0.979m, "53,41"),
        Items =
        [
            new(ReceiptItemValues.From("BANAN", quantity: 1.24m, totalPrice: 14.90m), 0.94m),
            new(ReceiptItemValues.From("ÄGG FRIGÅENDE 12P", totalPrice: 38.51m), 0.91m),
        ],
        VatBreakdown = [VatBreakdown.From(6.00m, 3.03m, 0.965m)],
    };

    private static ReceiptCorrections SameAsRead(Receipt receipt) => new()
    {
        Merchant = receipt.Merchant?.Value,
        TransactionDate = receipt.TransactionDate?.Value,
        TransactionTime = receipt.TransactionTime?.Value,
        CurrencyCode = receipt.CurrencyCode,
        Subtotal = receipt.Subtotal?.Value.Amount,
        TotalTax = receipt.TotalTax?.Value.Amount,
        Tip = receipt.Tip?.Value.Amount,
        Total = receipt.Total?.Value.Amount,
        Items = [.. receipt.Items.Select(item => new ReceiptItemCorrection(item.Id, item.Values))],
    };

    private static Receipt Processing() => InStatus(ReceiptStatus.Processing);

    private static Receipt Reviewed()
    {
        var receipt = Processing();

        receipt.RecordExtraction(WillysReading(), ReadAt);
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

        switch (status)
        {
            case ReceiptStatus.Processing:
                return receipt;

            case ReceiptStatus.Failed:
                receipt.Fail(ReceiptFailureReason.ProviderError, UploadedAt.AddSeconds(14));
                return receipt;

            default:
                receipt.CompleteExtraction(UploadedAt.AddSeconds(14));
                break;
        }

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(UploadedAt.AddMinutes(3));
        }

        return receipt;
    }
}
