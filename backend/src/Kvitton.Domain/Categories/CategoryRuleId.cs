namespace Kvitton.Domain.Categories;

public readonly record struct CategoryRuleId
{
    public CategoryRuleId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException(
                "A category rule id must be a real value, not the empty Guid.",
                nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static CategoryRuleId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
