using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Budgets;

public class BudgetTests
{
    private static readonly Guid User = Guid.NewGuid();
    private static readonly CategoryId Groceries = CategoryId.New();
    private static readonly DateOnly Start = new(2026, 7, 1);

    private static Budget ACategoryBudget() =>
        Budget.Create(
            BudgetId.New(),
            User,
            Groceries,
            BudgetPeriodType.Monthly,
            Money.From(2000m, "SEK"),
            Start);

    [Fact]
    public void A_new_budget_carries_everything_it_was_given_and_is_active()
    {
        var id = BudgetId.New();

        var budget = Budget.Create(
            id, User, Groceries, BudgetPeriodType.Monthly, Money.From(2000m, "SEK"), Start);

        Assert.Equal(id, budget.Id);
        Assert.Equal(User, budget.UserId);
        Assert.Equal(Groceries, budget.CategoryId);
        Assert.Equal(BudgetPeriodType.Monthly, budget.PeriodType);
        Assert.Equal(2000m, budget.AmountLimit.Amount);
        Assert.Equal("SEK", budget.AmountLimit.CurrencyCode);
        Assert.Equal("SEK", budget.CurrencyCode);
        Assert.Equal(Start, budget.StartDate);
        Assert.True(budget.IsActive);
    }

    [Fact]
    public void A_null_category_is_the_period_total_and_is_allowed()
    {
        var budget = Budget.Create(
            BudgetId.New(), User, categoryId: null, BudgetPeriodType.Weekly, Money.From(700m, "SEK"), Start);

        Assert.Null(budget.CategoryId);
    }

    [Fact]
    public void A_budget_must_belong_to_a_real_user()
    {
        Assert.Throws<ArgumentException>(() => Budget.Create(
            BudgetId.New(), Guid.Empty, Groceries, BudgetPeriodType.Monthly, Money.From(2000m, "SEK"), Start));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    public void A_budget_limit_must_be_positive(decimal amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Budget.Create(
            BudgetId.New(), User, Groceries, BudgetPeriodType.Monthly, Money.From(amount, "SEK"), Start));
    }

    [Fact]
    public void An_undefined_period_type_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Budget.Create(
            BudgetId.New(), User, Groceries, (BudgetPeriodType)7, Money.From(2000m, "SEK"), Start));
    }

    [Fact]
    public void A_budget_needs_a_real_start_date()
    {
        Assert.Throws<ArgumentException>(() => Budget.Create(
            BudgetId.New(), User, Groceries, BudgetPeriodType.Monthly, Money.From(2000m, "SEK"), default));
    }

    [Fact]
    public void Revise_replaces_category_period_and_limit_together()
    {
        var budget = ACategoryBudget();

        budget.Revise(categoryId: null, BudgetPeriodType.Weekly, Money.From(2500m, "SEK"));

        Assert.Null(budget.CategoryId);
        Assert.Equal(BudgetPeriodType.Weekly, budget.PeriodType);
        Assert.Equal(2500m, budget.AmountLimit.Amount);
    }

    [Fact]
    public void Revise_leaves_the_start_date_and_currency_untouched()
    {
        var budget = ACategoryBudget();

        budget.Revise(Groceries, BudgetPeriodType.Monthly, Money.From(3000m, "SEK"));

        Assert.Equal(Start, budget.StartDate);
        Assert.Equal("SEK", budget.CurrencyCode);
    }

    [Fact]
    public void Revise_refuses_a_new_limit_in_a_different_currency()
    {
        var budget = ACategoryBudget();

        Assert.Throws<CurrencyMismatchException>(
            () => budget.Revise(Groceries, BudgetPeriodType.Monthly, Money.From(200m, "EUR")));
    }

    [Fact]
    public void Revise_refuses_a_non_positive_limit()
    {
        var budget = ACategoryBudget();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => budget.Revise(Groceries, BudgetPeriodType.Monthly, Money.From(0m, "SEK")));
    }

    [Fact]
    public void Deactivate_and_activate_flip_the_flag()
    {
        var budget = ACategoryBudget();

        budget.Deactivate();
        Assert.False(budget.IsActive);

        budget.Activate();
        Assert.True(budget.IsActive);
    }
}
