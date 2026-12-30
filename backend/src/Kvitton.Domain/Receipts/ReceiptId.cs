namespace Kvitton.Domain.Receipts;

public readonly record struct ReceiptId
{
    public ReceiptId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException(
                "A receipt id must be a real value, not the empty Guid.",
                nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static ReceiptId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
