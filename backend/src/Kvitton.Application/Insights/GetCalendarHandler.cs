using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Insights;

internal sealed class GetCalendarHandler : IRequestHandler<GetCalendar, Result<CalendarInsightsView>>
{
    private readonly ISpendingInsightsReadModel _receipts;
    private readonly IClock _clock;

    public GetCalendarHandler(ISpendingInsightsReadModel receipts, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _clock = clock;
    }

    public async Task<Result<CalendarInsightsView>> HandleAsync(
        GetCalendar request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (year, month) = request.Year is { } wantedYear && request.Month is { } wantedMonth
            ? (wantedYear, wantedMonth)
            : ThisMonth();

        var from = new DateOnly(year, month, 1);
        var to = new DateOnly(year, month, DateTime.DaysInMonth(year, month));

        var rows = await _receipts
            .ReadAsync(request.UserId, from, to, cancellationToken)
            .ConfigureAwait(false);

        var byDay = Aggregate(rows);

        var days = new List<CalendarDay>(to.Day);

        for (var day = 1; day <= to.Day; day++)
        {
            var date = new DateOnly(year, month, day);
            var totals = byDay.GetValueOrDefault(date);

            days.Add(new CalendarDay(date, totals.Spent, totals.Receipts, totals.WithoutTotal));
        }

        return new CalendarInsightsView(
            year,
            month,
            from,
            to,
            SpendingReceiptRows.SingleCurrency(rows),
            days,
            MostCommonWeekday(rows),
            MostCommonHour(rows),
            rows.Count(row => row.Time is null),
            days.Count(day => day.ReceiptCount == 0));
    }

    private (int Year, int Month) ThisMonth()
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        return (today.Year, today.Month);
    }

    private static Dictionary<DateOnly, DayTotals> Aggregate(IReadOnlyList<SpendingReceiptRow> rows)
    {
        var totals = new Dictionary<DateOnly, DayTotals>();

        foreach (var row in rows)
        {
            totals[row.Date] = totals.GetValueOrDefault(row.Date).Add(row.Total);
        }

        return totals;
    }

    private static DayOfWeek? MostCommonWeekday(IReadOnlyList<SpendingReceiptRow> rows) => rows
        .GroupBy(row => row.Date.DayOfWeek)
        .OrderByDescending(group => group.Count())
        .ThenBy(group => IsoWeekOrder(group.Key))
        .Select(group => (DayOfWeek?)group.Key)
        .FirstOrDefault();

    private static int IsoWeekOrder(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;

    private static int? MostCommonHour(IReadOnlyList<SpendingReceiptRow> rows) => rows
        .Where(row => row.Time is not null)
        .GroupBy(row => row.Time!.Value.Hour)
        .OrderByDescending(group => group.Count())
        .ThenBy(group => group.Key)
        .Select(group => (int?)group.Key)
        .FirstOrDefault();

    private readonly record struct DayTotals(decimal Spent, int Receipts, int WithoutTotal)
    {
        public DayTotals Add(decimal? total) => new(
            Spent + (total ?? decimal.Zero),
            Receipts + 1,
            WithoutTotal + (total is null ? 1 : 0));
    }
}
