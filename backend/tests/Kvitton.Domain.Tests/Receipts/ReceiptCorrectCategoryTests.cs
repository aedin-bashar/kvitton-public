using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptCorrectCategoryTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly DateTimeOffset UploadedAt = new(2026, 8, 25, 9, 0, 0, TimeSpan.Zero);

    private static readonly CategoryId Livsmedel = new(Guid.NewGuid());

    private static readonly CategoryId Drycker = new(Guid.NewGuid());

    [Fact]
    public void A_genuine_change_is_applied_and_reported_as_changed()
    {
        var receipt = Categorized(ReceiptStatus.NeedsReview, Livsmedel);
        var correctedAt = UploadedAt.AddMinutes(5);

        var changed = receipt.CorrectCategory(Drycker, correctedAt);

        Assert.True(changed);
        Assert.Equal(Drycker, receipt.CategoryId);
        Assert.Equal(correctedAt, receipt.UpdatedAtUtc);
    }

    [Fact]
    public void Explicit_selection_protects_an_unchanged_category_without_learning_a_different_value()
    {
        var receipt = Categorized(ReceiptStatus.NeedsReview, Livsmedel);
        var stampedAt = receipt.UpdatedAtUtc;

        var changed = receipt.CorrectCategory(Livsmedel, stampedAt.AddMinutes(5));

        Assert.False(changed);
        Assert.Equal(Livsmedel, receipt.CategoryId);
        Assert.Equal(stampedAt.AddMinutes(5), receipt.UpdatedAtUtc);
        Assert.True(receipt.CategoryProtectedByUser);
    }

    [Fact]
    public void Allowed_on_a_confirmed_receipt_with_no_reopen_first()
    {
        var receipt = Categorized(ReceiptStatus.Confirmed, Livsmedel);

        var changed = receipt.CorrectCategory(Drycker, UploadedAt.AddMinutes(5));

        Assert.True(changed);
        Assert.Equal(Drycker, receipt.CategoryId);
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

        Assert.Throws<InvalidReceiptOperationException>(
            () => receipt.CorrectCategory(Drycker, UploadedAt.AddMinutes(5)));
    }

    private static Receipt Categorized(ReceiptStatus status, CategoryId categoryId)
    {
        var receipt = InStatus(ReceiptStatus.Processing);

        receipt.Categorize([], [], categoryId, UploadedAt.AddSeconds(14));

        Advance(receipt, from: ReceiptStatus.Processing, to: status);

        return receipt;
    }

    private static Receipt InStatus(ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);

        Advance(receipt, from: ReceiptStatus.Uploaded, to: status);

        return receipt;
    }

    private static void Advance(Receipt receipt, ReceiptStatus from, ReceiptStatus to)
    {
        if (from == to)
        {
            return;
        }

        if (from is ReceiptStatus.Uploaded)
        {
            receipt.Queue(UploadedAt.AddSeconds(1));

            if (to is ReceiptStatus.Queued)
            {
                return;
            }

            if (to is ReceiptStatus.WaitingForQuota)
            {
                receipt.WaitForQuota(
                    ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                    UploadedAt.AddSeconds(11),
                    null);
                return;
            }

            receipt.BeginProcessing(UploadedAt.AddSeconds(11));
            Advance(receipt, ReceiptStatus.Processing, to);
            return;
        }

        if (from is ReceiptStatus.Processing)
        {
            if (to is ReceiptStatus.Processing)
            {
                return;
            }

            if (to is ReceiptStatus.Failed)
            {
                receipt.Fail(ReceiptFailureReason.ProviderError, UploadedAt.AddSeconds(14));
                return;
            }

            receipt.CompleteExtraction(UploadedAt.AddSeconds(14));
            Advance(receipt, ReceiptStatus.NeedsReview, to);
            return;
        }

        if (from is ReceiptStatus.NeedsReview)
        {
            if (to is ReceiptStatus.NeedsReview)
            {
                return;
            }

            receipt.Confirm(UploadedAt.AddSeconds(20));
        }
    }
}
