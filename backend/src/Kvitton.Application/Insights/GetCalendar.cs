using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Insights;

public sealed record GetCalendar(Guid UserId, int? Year, int? Month)
    : IRequest<Result<CalendarInsightsView>>;

public sealed record CalendarInsightsView(
    int Year,
    int Month,
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    IReadOnlyList<CalendarDay> Days,
    DayOfWeek? MostCommonWeekday,
    int? MostCommonHour,
    int ReceiptsWithoutTime,
    int DaysWithoutPurchase);

public sealed record CalendarDay(
    DateOnly Date,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutTotal);
