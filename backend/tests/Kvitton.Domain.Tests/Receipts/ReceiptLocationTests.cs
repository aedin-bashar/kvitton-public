using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptLocationTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly DateTimeOffset UploadedAt = new(2026, 8, 26, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ClearedAt = UploadedAt.AddDays(40);

    [Fact]
    public void A_coordinate_recorded_on_an_uploaded_receipt_is_stamped_as_device_gps()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);
        var capturedAt = UploadedAt.AddSeconds(2);

        receipt.RecordDeviceLocation(59.3293m, 18.0686m, capturedAt);

        Assert.Equal(59.3293m, receipt.Latitude);
        Assert.Equal(18.0686m, receipt.Longitude);
        Assert.Equal(ReceiptLocationSource.DeviceGps, receipt.LocationSource);
        Assert.Equal(capturedAt, receipt.LocationCapturedAtUtc);
        Assert.Equal(capturedAt, receipt.UpdatedAtUtc);
    }

    [Fact]
    public void The_captured_instant_is_normalised_to_utc()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);
        var capturedInStockholm = new DateTimeOffset(2026, 8, 26, 11, 0, 2, TimeSpan.FromHours(2));

        receipt.RecordDeviceLocation(59.3293m, 18.0686m, capturedInStockholm);

        Assert.Equal(TimeSpan.Zero, receipt.LocationCapturedAtUtc!.Value.Offset);
        Assert.Equal(capturedInStockholm.ToUniversalTime(), receipt.LocationCapturedAtUtc);
    }

    [Theory]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public void Refused_outside_uploaded(ReceiptStatus status)
    {
        var receipt = InStatus(status);

        Assert.Throws<InvalidReceiptOperationException>(
            () => receipt.RecordDeviceLocation(59.3293m, 18.0686m, UploadedAt.AddSeconds(30)));
    }

    [Fact]
    public void Clearing_a_recorded_coordinate_forgets_all_four_columns_and_stamps_updated()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);
        receipt.RecordDeviceLocation(59.3293m, 18.0686m, UploadedAt.AddSeconds(2));

        var changed = receipt.ClearLocation(ClearedAt);

        Assert.True(changed);
        Assert.Null(receipt.Latitude);
        Assert.Null(receipt.Longitude);
        Assert.Null(receipt.LocationSource);
        Assert.Null(receipt.LocationCapturedAtUtc);
        Assert.Equal(ClearedAt, receipt.UpdatedAtUtc);
    }

    [Fact]
    public void Clearing_a_receipt_that_has_no_location_changes_nothing()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);
        var before = receipt.UpdatedAtUtc;

        var changed = receipt.ClearLocation(ClearedAt);

        Assert.False(changed);
        Assert.Equal(before, receipt.UpdatedAtUtc);
    }

    [Fact]
    public void Clearing_twice_is_a_no_op_the_second_time()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);
        receipt.RecordDeviceLocation(59.3293m, 18.0686m, UploadedAt.AddSeconds(2));

        Assert.True(receipt.ClearLocation(ClearedAt));
        var afterFirst = receipt.UpdatedAtUtc;

        Assert.False(receipt.ClearLocation(ClearedAt.AddDays(1)));
        Assert.Equal(afterFirst, receipt.UpdatedAtUtc);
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
        var receipt = LocatedInStatus(status);

        var changed = receipt.ClearLocation(ClearedAt);

        Assert.True(changed);
        Assert.Null(receipt.LocationSource);
        Assert.Equal(status, receipt.Status);
    }

    [Fact]
    public void The_cleared_instant_is_normalised_to_utc()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);
        receipt.RecordDeviceLocation(59.3293m, 18.0686m, UploadedAt.AddSeconds(2));

        var clearedInStockholm = new DateTimeOffset(2026, 10, 6, 11, 0, 0, TimeSpan.FromHours(2));
        receipt.ClearLocation(clearedInStockholm);

        Assert.Equal(TimeSpan.Zero, receipt.UpdatedAtUtc.Offset);
        Assert.Equal(clearedInStockholm.ToUniversalTime(), receipt.UpdatedAtUtc);
    }

    private static Receipt LocatedInStatus(ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);

        receipt.RecordDeviceLocation(59.3293m, 18.0686m, UploadedAt.AddSeconds(2));

        if (status is ReceiptStatus.Uploaded)
        {
            return receipt;
        }

        receipt.Queue(UploadedAt.AddSeconds(3));

        if (status is ReceiptStatus.Queued)
        {
            return receipt;
        }

        if (status is ReceiptStatus.WaitingForQuota)
        {
            receipt.WaitForQuota(
                ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                UploadedAt.AddSeconds(4),
                null);
            return receipt;
        }

        receipt.BeginProcessing(UploadedAt.AddSeconds(4));

        if (status is ReceiptStatus.Processing)
        {
            return receipt;
        }

        if (status is ReceiptStatus.Failed)
        {
            receipt.Fail(ReceiptFailureReason.ProviderError, UploadedAt.AddSeconds(5));
            return receipt;
        }

        receipt.CompleteExtraction(UploadedAt.AddSeconds(5));

        if (status is ReceiptStatus.NeedsReview)
        {
            return receipt;
        }

        receipt.Confirm(UploadedAt.AddSeconds(6));

        return receipt;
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
