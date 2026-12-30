using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

public sealed record GetSpendingTrend(Guid UserId, TrendGranularity Granularity, int Periods, DateOnly? EndDate = null, DateOnly? StartDate = null)
    : IRequest<Result<SpendingTrendView>>
{
    public const TrendGranularity DefaultGranularity = TrendGranularity.Month;

    public const int DefaultPeriods = 12;

    public const int MaximumPeriods = 120;

    public const int ShortRollingWindow = 3;

    public const int LongRollingWindow = 12;
}

public sealed record SpendingTrendView(
    TrendGranularity Granularity,
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    IReadOnlyList<SpendingTrendPoint> Points);

public sealed record SpendingTrendPoint(
    string Key,
    DateOnly From,
    DateOnly To,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutTotal,
    decimal? RollingThreeMonthAverage,
    decimal? RollingTwelveMonthAverage);
