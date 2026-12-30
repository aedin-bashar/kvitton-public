namespace Kvitton.Domain.Receipts;

public enum ReceiptFailureReason : byte
{
    UnreadableImage = 1,

    ProviderError = 2,

    ProviderTimeout = 3,

    UnsupportedContent = 4,

    InternalError = 5,
}
