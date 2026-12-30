using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Insights;

public sealed record GetForecast(Guid UserId) : IRequest<Result<ForecastView>>;

public sealed record ForecastView(
    int Year,
    int Month,
    DateOnly AsOf,
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    decimal SpentSoFar,
    int ReceiptCount,
    int ReceiptsWithoutTotal,
    int DaysElapsed,
    int DaysInMonth,
    decimal ProjectedTotal,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    decimal PreviousTotalSpent,
    int PreviousReceiptCount,
    decimal? ChangePercentage);
