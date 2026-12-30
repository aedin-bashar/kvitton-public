using Kvitton.Domain.Common;

namespace Kvitton.Domain.Receipts;

public sealed class InvalidReceiptTransitionException : DomainException
{
    public InvalidReceiptTransitionException(
        ReceiptId receiptId,
        ReceiptStatus from,
        ReceiptStatus to,
        string trigger)
        : base($"Receipt {receiptId} cannot go from {from} to {to} via {trigger}().")
    {
        ReceiptId = receiptId;
        From = from;
        To = to;
        Trigger = trigger;
    }

    public ReceiptId ReceiptId { get; }

    public ReceiptStatus From { get; }

    public ReceiptStatus To { get; }

    public string Trigger { get; }
}
