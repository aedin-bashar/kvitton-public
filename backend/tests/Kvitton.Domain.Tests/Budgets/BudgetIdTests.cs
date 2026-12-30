using Kvitton.Domain.Budgets;

namespace Kvitton.Domain.Tests.Budgets;

public class BudgetIdTests
{
    [Fact]
    public void It_wraps_a_real_guid()
    {
        var value = Guid.NewGuid();

        var id = new BudgetId(value);

        Assert.Equal(value, id.Value);
    }

    [Fact]
    public void The_empty_guid_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new BudgetId(Guid.Empty));
    }

    [Fact]
    public void New_mints_a_distinct_id_each_time()
    {
        Assert.NotEqual(BudgetId.New(), BudgetId.New());
    }

    [Fact]
    public void Two_ids_over_the_same_guid_are_equal()
    {
        var value = Guid.NewGuid();

        Assert.Equal(new BudgetId(value), new BudgetId(value));
    }
}
