namespace Kvitton.Application.Receipts;

public interface IReceiptUploadLimits
{
    public int MaxUploadBytes { get; }

    public int MaxStoredBytes { get; }
}
