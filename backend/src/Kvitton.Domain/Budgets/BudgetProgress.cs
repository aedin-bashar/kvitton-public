using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Budgets;

public sealed record BudgetProgress
{
    private BudgetProgress(
        BudgetId budgetId,
        BudgetPeriod period,
        Money limit,
        Money spent,
        Money remaining,
        decimal fractionUsed,
        int daysElapsed,
        int daysRemaining,
        Money projected,
        Money projectedOverspend)
    {
        BudgetId = budgetId;
        Period = period;
        Limit = limit;
        Spent = spent;
        Remaining = remaining;
        FractionUsed = fractionUsed;
        DaysElapsed = daysElapsed;
        DaysRemaining = daysRemaining;
        Projected = projected;
        ProjectedOverspend = projectedOverspend;
    }

    public BudgetId BudgetId { get; }

    public BudgetPeriod Period { get; }

    public Money Limit { get; }

    public Money Spent { get; }

    public Money Remaining { get; }

    public decimal FractionUsed { get; }

    public int DaysElapsed { get; }

    public int DaysRemaining { get; }

    public Money Projected { get; }

    public Money ProjectedOverspend { get; }

    public bool IsOverBudget => Spent.Amount > Limit.Amount;

    public bool IsProjectedToExceed => Projected.Amount > Limit.Amount;

    public static BudgetProgress Of(Budget budget, Money spentThisPeriod, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(spentThisPeriod);

        var limit = budget.AmountLimit;

        if (!string.Equals(spentThisPeriod.CurrencyCode, limit.CurrencyCode, StringComparison.Ordinal))
        {
            throw new CurrencyMismatchException(limit.CurrencyCode, spentThisPeriod.CurrencyCode);
        }

        var period = BudgetPeriod.Containing(budget.PeriodType, asOf);
        var daysInPeriod = period.Days;
        var daysElapsed = Math.Clamp(asOf.DayNumber - period.Start.DayNumber + 1, 1, daysInPeriod);
        var daysRemaining = daysInPeriod - daysElapsed;

        var remaining = limit - spentThisPeriod;
        var fractionUsed = spentThisPeriod.Amount / limit.Amount;

        var projectedAmount = daysElapsed >= daysInPeriod
            ? spentThisPeriod.Amount
            : decimal.Round(
                spentThisPeriod.Amount / daysElapsed * daysInPeriod,
                Money.Scale,
                MidpointRounding.AwayFromZero);

        var projected = Money.From(projectedAmount, limit.CurrencyCode);

        var projectedOverspend = Money.From(
            Math.Max(decimal.Zero, projectedAmount - limit.Amount),
            limit.CurrencyCode);

        return new BudgetProgress(
            budget.Id,
            period,
            limit,
            spentThisPeriod,
            remaining,
            fractionUsed,
            daysElapsed,
            daysRemaining,
            projected,
            projectedOverspend);
    }
}
