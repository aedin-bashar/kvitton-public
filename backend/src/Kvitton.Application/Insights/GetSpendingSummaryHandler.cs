using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Insights;

internal sealed class GetSpendingSummaryHandler
    : IRequestHandler<GetSpendingSummary, Result<SpendingSummaryView>>
{
    private readonly ISpendingInsightsReadModel _receipts;
    private readonly IClock _clock;

    public GetSpendingSummaryHandler(ISpendingInsightsReadModel receipts, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _clock = clock;
    }

    public async Task<Result<SpendingSummaryView>> HandleAsync(
        GetSpendingSummary request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var period = request.From is { } from && request.To is { } to
            ? new SpendingPeriod(from, to)

            : SpendingPeriod.MonthOf(DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime));

        var previous = period.Previous();

        var rows = await _receipts
            .ReadAsync(request.UserId, previous.From, period.To, cancellationToken)
            .ConfigureAwait(false);

        var current = Within(rows, period);
        var earlier = Within(rows, previous);

        var totals = current
            .Where(row => row.Total is not null)
            .Select(row => row.Total!.Value)
            .ToArray();

        var totalSpent = totals.Sum();
        var previousTotalSpent = earlier.Sum(row => row.Total ?? decimal.Zero);

        var largest = current
            .Where(row => row.Total is not null)
            .OrderByDescending(row => row.Total!.Value)
            .ThenBy(row => row.ReceiptId.Value)
            .FirstOrDefault();

        return new SpendingSummaryView(
            period.From,
            period.To,

            SpendingReceiptRows.SingleCurrency(rows),
            totalSpent,
            current.Count,
            current.Count - totals.Length,
            totals.Length == 0 ? null : Round(totalSpent / totals.Length),
            Median(totals),
            largest?.Total,
            largest?.ReceiptId,
            previous.From,
            previous.To,
            previousTotalSpent,
            earlier.Count,
            Change(totalSpent, previousTotalSpent));
    }

    private static IReadOnlyList<SpendingReceiptRow> Within(
        IReadOnlyList<SpendingReceiptRow> rows,
        SpendingPeriod period) =>
    [
        .. rows.Where(row => row.Date >= period.From && row.Date <= period.To),
    ];

    private static decimal? Median(IReadOnlyList<decimal> totals)
    {
        if (totals.Count == 0)
        {
            return null;
        }

        var sorted = totals.Order().ToArray();
        var middle = sorted.Length / 2;

        return sorted.Length % 2 == 1
            ? sorted[middle]
            : Round((sorted[middle - 1] + sorted[middle]) / 2m);
    }

    private static decimal? Change(decimal total, decimal previousTotal) =>
        previousTotal == decimal.Zero
            ? null
            : Math.Round((total - previousTotal) / previousTotal * 100m, 1, MidpointRounding.ToEven);

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.ToEven);
}
