namespace Kvitton.Domain.Merchants;

public readonly record struct MerchantId
{
    public MerchantId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException(
                "A merchant id must be a real value, not the empty Guid.",
                nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static MerchantId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
