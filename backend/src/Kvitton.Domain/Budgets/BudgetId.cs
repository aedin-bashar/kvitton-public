namespace Kvitton.Domain.Budgets;

public readonly record struct BudgetId
{
    public BudgetId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException(
                "A budget id must be a real value, not the empty Guid.",
                nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static BudgetId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
