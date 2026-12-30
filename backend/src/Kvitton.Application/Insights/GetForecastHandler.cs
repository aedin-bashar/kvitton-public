using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Insights;

internal sealed class GetForecastHandler : IRequestHandler<GetForecast, Result<ForecastView>>
{
    private readonly ISpendingInsightsReadModel _receipts;
    private readonly IClock _clock;

    public GetForecastHandler(ISpendingInsightsReadModel receipts, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _clock = clock;
    }

    public async Task<Result<ForecastView>> HandleAsync(
        GetForecast request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        var month = SpendingPeriod.MonthOf(today);
        var previousMonth = month.Previous();

        var rows = await _receipts
            .ReadAsync(request.UserId, previousMonth.From, month.To, cancellationToken)
            .ConfigureAwait(false);

        var soFar = rows.Where(row => row.Date >= month.From && row.Date <= today).ToArray();
        var earlier = rows.Where(row => row.Date >= previousMonth.From && row.Date <= previousMonth.To).ToArray();

        var spentSoFar = soFar.Sum(row => row.Total ?? decimal.Zero);
        var previousTotalSpent = earlier.Sum(row => row.Total ?? decimal.Zero);

        var daysElapsed = today.Day;
        var daysInMonth = month.To.Day;
        var projectedTotal = Round(spentSoFar / daysElapsed * daysInMonth);

        return new ForecastView(
            month.From.Year,
            month.From.Month,
            today,
            month.From,
            month.To,
            SpendingReceiptRows.SingleCurrency(rows),
            spentSoFar,
            soFar.Length,
            soFar.Count(row => row.Total is null),
            daysElapsed,
            daysInMonth,
            projectedTotal,
            previousMonth.From,
            previousMonth.To,
            previousTotalSpent,
            earlier.Length,
            Change(projectedTotal, previousTotalSpent));
    }

    private static decimal? Change(decimal projectedTotal, decimal previousTotal) =>
        previousTotal == decimal.Zero
            ? null
            : Math.Round(
                (projectedTotal - previousTotal) / previousTotal * 100m,
                1,
                MidpointRounding.ToEven);

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.ToEven);
}
