namespace Kvitton.Domain.Budgets;

public readonly record struct BudgetPeriod
{
    private BudgetPeriod(DateOnly start, DateOnly endExclusive)
    {
        Start = start;
        EndExclusive = endExclusive;
    }

    public DateOnly Start { get; }

    public DateOnly EndExclusive { get; }

    public int Days => EndExclusive.DayNumber - Start.DayNumber;

    public bool Contains(DateOnly date) => date >= Start && date < EndExclusive;

    public static BudgetPeriod Containing(BudgetPeriodType periodType, DateOnly date)
    {
        if (periodType is BudgetPeriodType.Weekly)
        {
            var offsetToMonday = ((int)date.DayOfWeek + 6) % 7;
            var weekStart = date.AddDays(-offsetToMonday);
            return new BudgetPeriod(weekStart, weekStart.AddDays(7));
        }

        if (periodType is BudgetPeriodType.Monthly)
        {
            var monthStart = new DateOnly(date.Year, date.Month, 1);
            return new BudgetPeriod(monthStart, monthStart.AddMonths(1));
        }

        throw new ArgumentOutOfRangeException(
            nameof(periodType),
            periodType,
            "A budget period is either monthly or weekly (spec §7.8).");
    }
}
