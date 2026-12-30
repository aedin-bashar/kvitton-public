using Kvitton.Domain.Budgets;

namespace Kvitton.Application.Budgets;

public sealed record BudgetView(
    Guid Id,
    Guid? CategoryId,
    BudgetPeriodType PeriodType,
    decimal AmountLimit,
    string CurrencyCode,
    DateOnly StartDate,
    bool IsActive,
    DateOnly PeriodStart,
    DateOnly PeriodEndExclusive,
    decimal Spent,
    decimal Remaining,
    decimal FractionUsed,
    int DaysElapsed,
    int DaysRemaining,
    decimal Projected,
    decimal ProjectedOverspend,
    bool IsOverBudget,
    bool IsProjectedToExceed)
{
    public static BudgetView Of(Budget budget, BudgetProgress progress)
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(progress);

        return new BudgetView(
            budget.Id.Value,
            budget.CategoryId?.Value,
            budget.PeriodType,
            budget.AmountLimit.Amount,
            budget.CurrencyCode,
            budget.StartDate,
            budget.IsActive,
            progress.Period.Start,
            progress.Period.EndExclusive,
            progress.Spent.Amount,
            progress.Remaining.Amount,
            progress.FractionUsed,
            progress.DaysElapsed,
            progress.DaysRemaining,
            progress.Projected.Amount,
            progress.ProjectedOverspend.Amount,
            progress.IsOverBudget,
            progress.IsProjectedToExceed);
    }
}
