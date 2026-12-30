using System.Globalization;

namespace Kvitton.Application.Insights;

public enum TrendGranularity
{
    Week = 1,

    Month = 2,

    Year = 3,
}

public sealed record TrendBucket
{
    private TrendBucket(TrendGranularity granularity, DateOnly from, DateOnly to)
    {
        Granularity = granularity;
        From = from;
        To = to;
    }

    public TrendGranularity Granularity { get; }

    public DateOnly From { get; }

    public DateOnly To { get; }

    public string Key => Granularity switch
    {
        TrendGranularity.Week => string.Create(
            CultureInfo.InvariantCulture,
            $"{ISOWeek.GetYear(StartOfDay):D4}-W{ISOWeek.GetWeekOfYear(StartOfDay):D2}"),
        TrendGranularity.Month => string.Create(
            CultureInfo.InvariantCulture,
            $"{From.Year:D4}-{From.Month:D2}"),
        TrendGranularity.Year => string.Create(CultureInfo.InvariantCulture, $"{From.Year:D4}"),
        _ => throw Unknown(Granularity),
    };

    private DateTime StartOfDay => From.ToDateTime(TimeOnly.MinValue);

    public static TrendBucket Containing(TrendGranularity granularity, DateOnly day) => granularity switch
    {
        TrendGranularity.Week => Spanning(
            granularity,
            day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
            days: 7),
        TrendGranularity.Month => new TrendBucket(
            granularity,
            new DateOnly(day.Year, day.Month, 1),
            new DateOnly(day.Year, day.Month, DateTime.DaysInMonth(day.Year, day.Month))),
        TrendGranularity.Year => new TrendBucket(
            granularity,
            new DateOnly(day.Year, 1, 1),
            new DateOnly(day.Year, 12, 31)),
        _ => throw Unknown(granularity),
    };

    public TrendBucket Shift(int buckets) => Granularity switch
    {
        TrendGranularity.Week => Containing(Granularity, From.AddDays(7 * buckets)),
        TrendGranularity.Month => Containing(Granularity, From.AddMonths(buckets)),
        TrendGranularity.Year => Containing(Granularity, From.AddYears(buckets)),
        _ => throw Unknown(Granularity),
    };

    public bool Contains(DateOnly day) => day >= From && day <= To;

    private static TrendBucket Spanning(TrendGranularity granularity, DateOnly from, int days) =>
        new(granularity, from, from.AddDays(days - 1));

    private static ArgumentOutOfRangeException Unknown(TrendGranularity granularity) =>
        new(nameof(granularity), granularity, "Not a trend granularity.");
}
