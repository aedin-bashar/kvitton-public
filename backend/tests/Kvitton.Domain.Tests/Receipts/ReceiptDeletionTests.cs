using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptDeletionTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly DateTimeOffset UploadedAt = new(2026, 9, 15, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset DeletedAt = UploadedAt.AddDays(3);

    [Fact]
    public void Deleting_stamps_deleted_at_and_updated_at()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);

        receipt.Delete(DeletedAt);

        Assert.Equal(DeletedAt, receipt.DeletedAtUtc);
        Assert.Equal(DeletedAt, receipt.UpdatedAtUtc);
    }

    [Fact]
    public void A_freshly_uploaded_receipt_is_not_deleted()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);

        Assert.Null(receipt.DeletedAtUtc);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public void Allowed_from_every_status(ReceiptStatus status)
    {
        var receipt = InStatus(status);

        receipt.Delete(DeletedAt);

        Assert.Equal(DeletedAt, receipt.DeletedAtUtc);
        Assert.Equal(status, receipt.Status);
    }

    [Fact]
    public void The_deleted_instant_is_normalised_to_utc()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);
        var deletedInStockholm = new DateTimeOffset(2026, 9, 18, 11, 0, 0, TimeSpan.FromHours(2));

        receipt.Delete(deletedInStockholm);

        Assert.Equal(TimeSpan.Zero, receipt.DeletedAtUtc!.Value.Offset);
        Assert.Equal(deletedInStockholm.ToUniversalTime(), receipt.DeletedAtUtc);
    }

    private static Receipt InStatus(ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);

        if (status is ReceiptStatus.Uploaded)
        {
            return receipt;
        }

        receipt.Queue(UploadedAt.AddSeconds(1));

        if (status is ReceiptStatus.Queued)
        {
            return receipt;
        }

        if (status is ReceiptStatus.WaitingForQuota)
        {
            receipt.WaitForQuota(
                ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                UploadedAt.AddSeconds(2),
                null);
            return receipt;
        }

        receipt.BeginProcessing(UploadedAt.AddSeconds(2));

        if (status is ReceiptStatus.Processing)
        {
            return receipt;
        }

        if (status is ReceiptStatus.Failed)
        {
            receipt.Fail(ReceiptFailureReason.ProviderError, UploadedAt.AddSeconds(3));
            return receipt;
        }

        receipt.CompleteExtraction(UploadedAt.AddSeconds(3));

        if (status is ReceiptStatus.NeedsReview)
        {
            return receipt;
        }

        receipt.Confirm(UploadedAt.AddSeconds(4));

        return receipt;
    }
}
