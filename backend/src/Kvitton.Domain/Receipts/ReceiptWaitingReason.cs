namespace Kvitton.Domain.Receipts;

public enum ReceiptWaitingReason : byte
{
    MonthlyFreeQuotaExhausted = 1,

    UserMonthlyCapReached = 2,

    ProviderUnavailable = 3,
}
