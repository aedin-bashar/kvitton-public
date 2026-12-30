namespace Kvitton.Domain.Categories;

public readonly record struct CategoryId
{
    public CategoryId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException(
                "A category id must be a real value, not the empty Guid.",
                nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static CategoryId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
