using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptBusinessExpenseTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly DateTimeOffset UploadedAt = new(2026, 8, 25, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_fresh_receipt_is_not_a_business_expense()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);

        Assert.False(receipt.IsBusinessExpense);
    }

    [Fact]
    public void Setting_the_flag_is_applied_and_reported_as_changed()
    {
        var receipt = InStatus(ReceiptStatus.NeedsReview);
        var setAt = UploadedAt.AddMinutes(5);

        var changed = receipt.SetBusinessExpense(true, setAt);

        Assert.True(changed);
        Assert.True(receipt.IsBusinessExpense);
        Assert.Equal(setAt, receipt.UpdatedAtUtc);
    }

    [Fact]
    public void Setting_the_flag_to_the_value_it_already_has_changes_nothing_and_does_not_stamp()
    {
        var receipt = InStatus(ReceiptStatus.NeedsReview);
        var stampedAt = receipt.UpdatedAtUtc;

        var changed = receipt.SetBusinessExpense(false, stampedAt.AddMinutes(5));

        Assert.False(changed);
        Assert.False(receipt.IsBusinessExpense);
        Assert.Equal(stampedAt, receipt.UpdatedAtUtc);
    }

    [Fact]
    public void Allowed_on_a_confirmed_receipt_with_no_reopen_first()
    {
        var receipt = InStatus(ReceiptStatus.Confirmed);

        var changed = receipt.SetBusinessExpense(true, UploadedAt.AddMonths(2));

        Assert.True(changed);
        Assert.True(receipt.IsBusinessExpense);
        Assert.Equal(ReceiptStatus.Confirmed, receipt.Status);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.Failed)]
    public void Refused_outside_needs_review_and_confirmed(ReceiptStatus status)
    {
        var receipt = InStatus(status);

        var thrown = Assert.Throws<InvalidReceiptOperationException>(
            () => receipt.SetBusinessExpense(true, UploadedAt.AddMinutes(5)));

        Assert.Equal(status, thrown.Status);
        Assert.Equal(nameof(Receipt.SetBusinessExpense), thrown.Operation);
    }

    private static Receipt InStatus(ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);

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
            receipt.Confirm(UploadedAt.AddSeconds(20));
        }

        return receipt;
    }
}
