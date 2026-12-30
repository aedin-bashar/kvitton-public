namespace Kvitton.Domain.Warranties;

public readonly record struct WarrantyTrackingId
{
    public WarrantyTrackingId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException(
                "A warranty id must be a real value, not the empty Guid.",
                nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static WarrantyTrackingId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
