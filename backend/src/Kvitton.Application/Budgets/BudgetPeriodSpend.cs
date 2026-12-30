using Kvitton.Application.Insights;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Budgets;

internal static class BudgetPeriodSpend
{
    public static async Task<BudgetProgress> ProgressAsync(
        Budget budget,
        ISpendingInsightsReadModel receipts,
        DateOnly asOf,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(receipts);

        var period = BudgetPeriod.Containing(budget.PeriodType, asOf);
        var lastDay = period.EndExclusive.AddDays(-1);
        var from = budget.StartDate > period.Start ? budget.StartDate : period.Start;

        var spent = decimal.Zero;

        if (from <= lastDay)
        {
            var rows = await receipts
                .ReadAsync(budget.UserId, from, lastDay, cancellationToken)
                .ConfigureAwait(false);

            spent = rows
                .Where(row =>
                    (budget.CategoryId is null || row.CategoryId == budget.CategoryId)
                    && string.Equals(row.CurrencyCode, budget.CurrencyCode, StringComparison.Ordinal))
                .Sum(row => row.Total ?? decimal.Zero);
        }

        var money = Money.From(
            decimal.Round(spent, Money.Scale, MidpointRounding.ToEven),
            budget.CurrencyCode);

        return budget.ProgressAt(money, asOf);
    }
}
