using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Budgets;

public class BudgetProgressTests
{
    private static readonly Guid User = Guid.NewGuid();
    private static readonly DateOnly Start = new(2026, 7, 1);

    private static Budget MonthlyBudget(decimal limit = 3000m) =>
        Budget.Create(
            BudgetId.New(), User, CategoryId.New(), BudgetPeriodType.Monthly, Money.From(limit, "SEK"), Start);

    [Fact]
    public void Half_way_through_the_month_at_half_the_limit_projects_under()
    {
        var progress = MonthlyBudget().ProgressAt(Money.From(1500m, "SEK"), new DateOnly(2026, 7, 16));

        Assert.Equal(Money.From(1500m, "SEK"), progress.Remaining);
        Assert.False(progress.IsOverBudget);
        Assert.Equal(0.5m, progress.FractionUsed);
        Assert.Equal(16, progress.DaysElapsed);
        Assert.Equal(15, progress.DaysRemaining);
        Assert.Equal(Money.From(2906.25m, "SEK"), progress.Projected);
        Assert.Equal(Money.From(0m, "SEK"), progress.ProjectedOverspend);
        Assert.False(progress.IsProjectedToExceed);
    }

    [Fact]
    public void A_blown_budget_reports_a_negative_remaining_and_the_overspend()
    {
        var progress = MonthlyBudget().ProgressAt(Money.From(3200m, "SEK"), new DateOnly(2026, 7, 16));

        Assert.Equal(Money.From(-200m, "SEK"), progress.Remaining);
        Assert.True(progress.IsOverBudget);
        Assert.Equal(Money.From(6200m, "SEK"), progress.Projected);
        Assert.Equal(Money.From(3200m, "SEK"), progress.ProjectedOverspend);
        Assert.True(progress.IsProjectedToExceed);
    }

    [Fact]
    public void A_pace_over_the_limit_warns_before_the_budget_is_actually_spent()
    {
        var progress = MonthlyBudget().ProgressAt(Money.From(2000m, "SEK"), new DateOnly(2026, 7, 16));

        Assert.False(progress.IsOverBudget);
        Assert.True(progress.IsProjectedToExceed);
        Assert.Equal(Money.From(3875m, "SEK"), progress.Projected);
        Assert.Equal(Money.From(875m, "SEK"), progress.ProjectedOverspend);
    }

    [Fact]
    public void On_the_last_day_the_projection_is_exactly_what_was_spent()
    {
        var progress = MonthlyBudget().ProgressAt(Money.From(3210.55m, "SEK"), new DateOnly(2026, 7, 31));

        Assert.Equal(0, progress.DaysRemaining);
        Assert.Equal(31, progress.DaysElapsed);
        Assert.Equal(Money.From(3210.55m, "SEK"), progress.Projected);
        Assert.Equal(Money.From(210.55m, "SEK"), progress.ProjectedOverspend);
    }

    [Fact]
    public void An_empty_period_projects_nothing_and_leaves_the_whole_limit()
    {
        var progress = MonthlyBudget().ProgressAt(Money.From(0m, "SEK"), new DateOnly(2026, 7, 16));

        Assert.Equal(Money.From(3000m, "SEK"), progress.Remaining);
        Assert.Equal(0m, progress.FractionUsed);
        Assert.Equal(Money.From(0m, "SEK"), progress.Projected);
        Assert.Equal(Money.From(0m, "SEK"), progress.ProjectedOverspend);
        Assert.False(progress.IsOverBudget);
        Assert.False(progress.IsProjectedToExceed);
    }

    [Fact]
    public void On_the_first_day_the_projection_is_that_day_times_the_month()
    {
        var progress = MonthlyBudget().ProgressAt(Money.From(100m, "SEK"), new DateOnly(2026, 7, 1));

        Assert.Equal(1, progress.DaysElapsed);
        Assert.Equal(30, progress.DaysRemaining);
        Assert.Equal(Money.From(3100m, "SEK"), progress.Projected);
        Assert.True(progress.IsProjectedToExceed);
    }

    [Fact]
    public void The_period_covers_the_month_the_day_falls_in()
    {
        var progress = MonthlyBudget().ProgressAt(Money.From(1m, "SEK"), new DateOnly(2026, 7, 16));

        Assert.Equal(new DateOnly(2026, 7, 1), progress.Period.Start);
        Assert.Equal(new DateOnly(2026, 8, 1), progress.Period.EndExclusive);
    }

    [Fact]
    public void A_weekly_budget_is_projected_over_its_own_seven_days()
    {
        var weekly = Budget.Create(
            BudgetId.New(), User, categoryId: null, BudgetPeriodType.Weekly, Money.From(700m, "SEK"), Start);

        var progress = weekly.ProgressAt(Money.From(300m, "SEK"), new DateOnly(2026, 7, 15));

        Assert.Equal(new DateOnly(2026, 7, 13), progress.Period.Start);
        Assert.Equal(3, progress.DaysElapsed);
        Assert.Equal(4, progress.DaysRemaining);
        Assert.Equal(Money.From(700m, "SEK"), progress.Projected);
        Assert.False(progress.IsProjectedToExceed);
    }

    [Fact]
    public void Spend_in_the_wrong_currency_is_a_defect_not_a_number()
    {
        Assert.Throws<CurrencyMismatchException>(
            () => MonthlyBudget().ProgressAt(Money.From(100m, "EUR"), new DateOnly(2026, 7, 16)));
    }

    [Fact]
    public void A_refund_heavy_period_can_run_negative_without_throwing()
    {
        var progress = MonthlyBudget().ProgressAt(Money.From(-100m, "SEK"), new DateOnly(2026, 7, 16));

        Assert.Equal(Money.From(3100m, "SEK"), progress.Remaining);
        Assert.False(progress.IsOverBudget);
        Assert.Equal(Money.From(0m, "SEK"), progress.ProjectedOverspend);
    }
}
