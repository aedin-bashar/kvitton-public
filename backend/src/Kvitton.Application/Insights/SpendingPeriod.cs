namespace Kvitton.Application.Insights;

public sealed record SpendingPeriod
{
    public SpendingPeriod(DateOnly from, DateOnly to)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(to, from);

        From = from;
        To = to;
    }

    public DateOnly From { get; }

    public DateOnly To { get; }

    public int LengthInDays => (To.DayNumber - From.DayNumber) + 1;

    public bool IsWholeCalendarMonth =>
        From.Day == 1
        && From.Year == To.Year
        && From.Month == To.Month
        && To.Day == DateTime.DaysInMonth(To.Year, To.Month);

    public bool IsWholeCalendarYear =>
        From.Year == To.Year
        && From is { Month: 1, Day: 1 }
        && To is { Month: 12, Day: 31 };

    public static SpendingPeriod MonthOf(DateOnly day) => new(
        new DateOnly(day.Year, day.Month, 1),
        new DateOnly(day.Year, day.Month, DateTime.DaysInMonth(day.Year, day.Month)));

    public SpendingPeriod Previous()
    {
        var previousTo = From.AddDays(-1);

        if (IsWholeCalendarYear)
        {
            return new SpendingPeriod(new DateOnly(From.Year - 1, 1, 1), previousTo);
        }

        if (IsWholeCalendarMonth)
        {
            return new SpendingPeriod(From.AddMonths(-1), previousTo);
        }

        var previousFrom = Math.Max(DateOnly.MinValue.DayNumber, previousTo.DayNumber - (LengthInDays - 1));

        return new SpendingPeriod(DateOnly.FromDayNumber(previousFrom), previousTo);
    }
}
