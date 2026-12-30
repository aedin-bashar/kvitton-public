namespace Kvitton.Domain.Receipts;

public enum ReceiptStatus : byte
{
    Uploaded = 1,

    Queued = 2,

    Processing = 3,

    WaitingForQuota = 4,

    NeedsReview = 5,

    Confirmed = 6,

    Failed = 7,
}
