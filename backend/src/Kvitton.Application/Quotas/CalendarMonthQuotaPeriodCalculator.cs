using System.Globalization;
using Kvitton.Domain.Quotas;

namespace Kvitton.Application.Quotas;

public sealed class CalendarMonthQuotaPeriodCalculator : IQuotaPeriodCalculator
{
    private const string KeyFormat = "yyyy-MM";

    private const int RenewalMinuteOfDay = 15;

    public string PeriodKeyAt(DateTimeOffset instant) =>
        instant.ToUniversalTime().ToString(KeyFormat, CultureInfo.InvariantCulture);

    public DateTimeOffset PeriodStartUtc(string periodKey)
    {
        var (year, month) = Split(periodKey);

        return new DateTimeOffset(year, month, 1, 0, 0, 0, TimeSpan.Zero);
    }

    public DateTimeOffset PeriodEndUtc(string periodKey)
    {
        var (year, month) = Split(periodKey);

        if (year is 9999 && month is 12)
        {
            throw new ArgumentException(
                $"Quota period '{periodKey}' is the last month a DateTimeOffset can represent, "
                + "so it has no end instant.",
                nameof(periodKey));
        }

        return new DateTimeOffset(year, month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(1);
    }

    public DateTimeOffset NextRenewalAtUtc(DateTimeOffset instant)
    {
        var utc = instant.ToUniversalTime();

        var thisMonth = new DateTimeOffset(
            utc.Year,
            utc.Month,
            1,
            0,
            RenewalMinuteOfDay,
            0,
            TimeSpan.Zero);

        if (utc < thisMonth)
        {
            return thisMonth;
        }

        if (utc.Year is 9999 && utc.Month is 12)
        {
            throw new ArgumentOutOfRangeException(
                nameof(instant),
                instant,
                "There is no month after December 9999, so no next renewal can be named.");
        }

        return thisMonth.AddMonths(1);
    }

    private static (int Year, int Month) Split(string periodKey)
    {
        QuotaPeriodKey.Require(periodKey, nameof(periodKey));

        var year = int.Parse(periodKey.AsSpan(0, 4), provider: CultureInfo.InvariantCulture);
        var month = int.Parse(periodKey.AsSpan(5, 2), provider: CultureInfo.InvariantCulture);

        if (year is 0)
        {
            throw new ArgumentException(
                $"Quota period '{periodKey}' names year zero, which is not a year.",
                nameof(periodKey));
        }

        return (year, month);
    }
}
