using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class TotalsCheckTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 7, 25, 9, 15, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ReadAt = UploadedAt.AddMinutes(1);

    private static readonly DateTimeOffset ReviewedAt = UploadedAt.AddMinutes(9);

    [Fact]
    public void Parts_that_add_up_to_the_printed_total_are_consistent()
    {
        var check = TotalsCheck.Of(Sek(594.00m), Sek(148.50m), tip: null, Sek(742.50m));

        Assert.Equal(TotalsCheckStatus.Consistent, check.Status);
        Assert.Equal(Sek(742.50m), check.ExpectedTotal);
        Assert.Equal(Sek(0m), check.Difference);
    }

    [Fact]
    public void A_tip_is_part_of_what_the_parts_come_to()
    {
        var check = TotalsCheck.Of(Sek(72.32m), Sek(8.68m), Sek(4.00m), Sek(85.00m));

        Assert.Equal(TotalsCheckStatus.Consistent, check.Status);
        Assert.Equal(Sek(85.00m), check.ExpectedTotal);
    }

    [Fact]
    public void A_tipped_receipt_would_be_flagged_if_the_tip_were_left_out()
    {
        var withoutTheTip = TotalsCheck.Of(Sek(72.32m), Sek(8.68m), tip: null, Sek(85.00m));

        Assert.Equal(TotalsCheckStatus.Inconsistent, withoutTheTip.Status);
        Assert.Equal(Sek(4.00m), withoutTheTip.Difference);
    }

    [Theory]
    [InlineData(100.00)]
    [InlineData(100.01)]
    [InlineData(99.99)]
    public void A_total_within_an_ore_of_the_parts_is_consistent(decimal total)
    {
        var check = TotalsCheck.Of(Sek(80.00m), Sek(20.00m), tip: null, Sek(total));

        Assert.Equal(TotalsCheckStatus.Consistent, check.Status);
        Assert.Equal(Sek(100.00m), check.ExpectedTotal);
    }

    [Theory]
    [InlineData(100.02)]
    [InlineData(99.98)]
    [InlineData(1000.00)]
    public void A_total_further_out_than_an_ore_is_inconsistent(decimal total)
    {
        var check = TotalsCheck.Of(Sek(80.00m), Sek(20.00m), tip: null, Sek(total));

        Assert.Equal(TotalsCheckStatus.Inconsistent, check.Status);
    }

    [Fact]
    public void The_difference_is_the_printed_total_less_what_the_parts_come_to()
    {
        Assert.Equal(
            Sek(12.50m),
            TotalsCheck.Of(Sek(80m), Sek(20m), tip: null, Sek(112.50m)).Difference);

        Assert.Equal(
            Sek(-12.50m),
            TotalsCheck.Of(Sek(80m), Sek(20m), tip: null, Sek(87.50m)).Difference);
    }

    [Fact]
    public void A_receipt_missing_any_of_the_three_terms_is_not_checked_at_all()
    {
        Assert.Equal(
            TotalsCheckStatus.NotCheckable,
            TotalsCheck.Of(null, Sek(20m), tip: null, Sek(100m)).Status);

        Assert.Equal(
            TotalsCheckStatus.NotCheckable,
            TotalsCheck.Of(Sek(80m), null, tip: null, Sek(100m)).Status);

        Assert.Equal(
            TotalsCheckStatus.NotCheckable,
            TotalsCheck.Of(Sek(80m), Sek(20m), tip: null, null).Status);
    }

    [Fact]
    public void An_unanswerable_check_carries_no_amounts()
    {
        var check = TotalsCheck.Of(null, null, null, null);

        Assert.Equal(TotalsCheckStatus.NotCheckable, check.Status);
        Assert.Null(check.ExpectedTotal);
        Assert.Null(check.Difference);
    }

    [Fact]
    public void A_receipt_nobody_tipped_on_is_checked_on_its_other_three_amounts()
    {
        var check = TotalsCheck.Of(Sek(80m), Sek(20m), tip: null, Sek(100m));

        Assert.Equal(TotalsCheckStatus.Consistent, check.Status);
    }

    [Fact]
    public void Amounts_in_two_currencies_are_not_added_together()
    {
        Assert.Throws<CurrencyMismatchException>(
            () => TotalsCheck.Of(Sek(80m), Money.From(20m, "EUR"), tip: null, Sek(100m)));
    }

    [Fact]
    public void A_receipt_nothing_has_read_has_nothing_to_check()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

        Assert.Equal(TotalsCheckStatus.NotCheckable, receipt.TotalsCheck.Status);
    }

    [Fact]
    public void A_reading_whose_amounts_agree_answers_consistent()
    {
        var receipt = Reviewable(Reading(subtotal: 72.32m, tax: 8.68m, tip: 4.00m, total: 85.00m));

        Assert.Equal(TotalsCheckStatus.Consistent, receipt.TotalsCheck.Status);
        Assert.Equal(Sek(85.00m), receipt.TotalsCheck.ExpectedTotal);
    }

    [Fact]
    public void Correcting_an_amount_moves_the_answer_with_it()
    {
        var receipt = Reviewable(Reading(subtotal: 80m, tax: 20m, tip: null, total: 100m));

        Assert.Equal(TotalsCheckStatus.Consistent, receipt.TotalsCheck.Status);

        receipt.UpdateExtractedData(
            new ReceiptCorrections
            {
                CurrencyCode = "SEK",
                Subtotal = 80m,
                TotalTax = 20m,
                Total = 130m,
            },
            ReviewedAt);

        Assert.Equal(TotalsCheckStatus.Inconsistent, receipt.TotalsCheck.Status);
        Assert.Equal(Sek(30m), receipt.TotalsCheck.Difference);

        receipt.UpdateExtractedData(
            new ReceiptCorrections
            {
                CurrencyCode = "SEK",
                Subtotal = 80m,
                TotalTax = 20m,
                Total = 100m,
            },
            ReviewedAt.AddMinutes(1));

        Assert.Equal(TotalsCheckStatus.Consistent, receipt.TotalsCheck.Status);
    }

    [Fact]
    public void A_receipt_that_does_not_add_up_is_confirmed_all_the_same()
    {
        var receipt = Reviewable(Reading(subtotal: 80m, tax: 20m, tip: null, total: 130m));

        Assert.Equal(TotalsCheckStatus.Inconsistent, receipt.TotalsCheck.Status);

        receipt.Confirm(ReviewedAt);

        Assert.Equal(ReceiptStatus.Confirmed, receipt.Status);

        Assert.Equal(TotalsCheckStatus.Inconsistent, receipt.TotalsCheck.Status);
    }

    private static Money Sek(decimal amount) => Money.From(amount, "SEK");

    private static ReceiptReading Reading(
        decimal? subtotal,
        decimal? tax,
        decimal? tip,
        decimal? total) =>
        new()
        {
            Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("WILLY:S"), 0.97m),
            Subtotal = subtotal is { } s ? ExtractedField<Money>.Extracted(Sek(s), 0.91m) : null,
            TotalTax = tax is { } t ? ExtractedField<Money>.Extracted(Sek(t), 0.90m) : null,
            Tip = tip is { } p ? ExtractedField<Money>.Extracted(Sek(p), 0.62m) : null,
            Total = total is { } o ? ExtractedField<Money>.Extracted(Sek(o), 0.94m) : null,
        };

    private static Receipt Reviewable(ReceiptReading reading)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

        receipt.Queue(UploadedAt.AddSeconds(1));
        receipt.BeginProcessing(UploadedAt.AddSeconds(11));
        receipt.RecordExtraction(reading, ReadAt);
        receipt.CompleteExtraction(ReadAt);

        return receipt;
    }
}
