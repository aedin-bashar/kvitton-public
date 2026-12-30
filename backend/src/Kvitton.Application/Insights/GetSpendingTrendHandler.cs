using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Insights;

internal sealed class GetSpendingTrendHandler
    : IRequestHandler<GetSpendingTrend, Result<SpendingTrendView>>
{
    private readonly ISpendingInsightsReadModel _receipts;
    private readonly IClock _clock;

    public GetSpendingTrendHandler(ISpendingInsightsReadModel receipts, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _clock = clock;
    }

    public async Task<Result<SpendingTrendView>> HandleAsync(
        GetSpendingTrend request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.StartDate is { } start && request.EndDate is { } end)
        {
            return await RangeAsync(request, start, end, cancellationToken).ConfigureAwait(false);
        }

        var newest = TrendBucket.Containing(
            request.Granularity,
            request.EndDate ?? DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime));

        var rollsAverages = request.Granularity is TrendGranularity.Month;
        var lead = rollsAverages ? GetSpendingTrend.LongRollingWindow - 1 : 0;

        var oldestDrawn = newest.Shift(-(request.Periods - 1));
        var series = Series(oldestDrawn.Shift(-lead), request.Periods + lead);

        var rows = await _receipts
            .ReadAsync(request.UserId, series[0].From, newest.To, cancellationToken)
            .ConfigureAwait(false);

        var history = rollsAverages
            ? await _receipts.ReadEarliestDateAsync(request.UserId, cancellationToken).ConfigureAwait(false)
            : null;

        var totals = Aggregate(rows, series, request.Granularity);

        var points = new List<SpendingTrendPoint>(request.Periods);

        for (var drawn = 0; drawn < request.Periods; drawn++)
        {
            var index = lead + drawn;
            var bucket = series[index];

            points.Add(new SpendingTrendPoint(
                bucket.Key,
                bucket.From,
                bucket.To,
                totals[index].Spent,
                totals[index].Receipts,
                totals[index].WithoutTotal,
                Rolling(series, totals, index, GetSpendingTrend.ShortRollingWindow, history),
                Rolling(series, totals, index, GetSpendingTrend.LongRollingWindow, history)));
        }

        return new SpendingTrendView(
            request.Granularity,
            oldestDrawn.From,
            newest.To,
            SpendingReceiptRows.SingleCurrency(rows),
            points);
    }

    private async Task<SpendingTrendView> RangeAsync(
        GetSpendingTrend request, DateOnly start, DateOnly end, CancellationToken cancellationToken)
    {
        var rows = await _receipts.ReadAsync(request.UserId, start, end, cancellationToken).ConfigureAwait(false);

        // Skip empty decades before the user's first receipt in the all-time view.
        if (start == new DateOnly(1900, 1, 1))
        {
            start = rows.Count == 0 ? end : rows.Min(static row => row.Date);
        }

        var series = new List<TrendBucket>();
        var bucket = TrendBucket.Containing(request.Granularity, start);
        while (bucket.From <= end)
        {
            series.Add(bucket);
            bucket = bucket.Shift(1);
        }

        var totals = Aggregate(rows, series, request.Granularity);
        var points = series.Select((part, index) => new SpendingTrendPoint(
            part.Key,
            part.From < start ? start : part.From,
            part.To > end ? end : part.To,
            totals[index].Spent,
            totals[index].Receipts,
            totals[index].WithoutTotal,
            null,
            null)).ToArray();

        return new SpendingTrendView(request.Granularity, start, end, SpendingReceiptRows.SingleCurrency(rows), points);
    }

    private static IReadOnlyList<TrendBucket> Series(TrendBucket oldest, int count)
    {
        var series = new TrendBucket[count];

        for (var step = 0; step < count; step++)
        {
            series[step] = oldest.Shift(step);
        }

        return series;
    }

    private static BucketTotals[] Aggregate(
        IReadOnlyList<SpendingReceiptRow> rows,
        IReadOnlyList<TrendBucket> series,
        TrendGranularity granularity)
    {
        var index = new Dictionary<string, int>(series.Count, StringComparer.Ordinal);

        for (var step = 0; step < series.Count; step++)
        {
            index[series[step].Key] = step;
        }

        var totals = new BucketTotals[series.Count];

        foreach (var row in rows)
        {
            if (!index.TryGetValue(TrendBucket.Containing(granularity, row.Date).Key, out var step))
            {
                continue;
            }

            totals[step] = totals[step].Add(row.Total);
        }

        return totals;
    }

    private static decimal? Rolling(
        IReadOnlyList<TrendBucket> series,
        IReadOnlyList<BucketTotals> totals,
        int index,
        int window,
        DateOnly? history)
    {
        if (history is not { } earliest)
        {
            return null;
        }

        var start = index - window + 1;

        if (start < 0 || series[start].From < TrendBucket.Containing(series[start].Granularity, earliest).From)
        {
            return null;
        }

        var spent = decimal.Zero;

        for (var step = start; step <= index; step++)
        {
            spent += totals[step].Spent;
        }

        return Math.Round(spent / window, 2, MidpointRounding.ToEven);
    }

    private readonly record struct BucketTotals(decimal Spent, int Receipts, int WithoutTotal)
    {
        public BucketTotals Add(decimal? total) => new(
            Spent + (total ?? decimal.Zero),
            Receipts + 1,
            WithoutTotal + (total is null ? 1 : 0));
    }
}
