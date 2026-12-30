using Kvitton.Domain.Common;

namespace Kvitton.Domain.Receipts;

public sealed class InvalidReceiptOperationException : DomainException
{
    public InvalidReceiptOperationException(
        ReceiptId receiptId,
        ReceiptStatus status,
        string operation)
        : base($"Receipt {receiptId} is {status} and cannot {operation}().")
    {
        ReceiptId = receiptId;
        Status = status;
        Operation = operation;
    }

    public ReceiptId ReceiptId { get; }

    public ReceiptStatus Status { get; }

    public string Operation { get; }
}
