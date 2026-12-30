using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Insights;

internal sealed class GetSpendingByMerchantHandler
    : IRequestHandler<GetSpendingByMerchant, Result<MerchantBreakdownView>>
{
    private readonly ISpendingInsightsReadModel _receipts;
    private readonly IMerchantRepository _merchants;
    private readonly IClock _clock;

    public GetSpendingByMerchantHandler(
        ISpendingInsightsReadModel receipts,
        IMerchantRepository merchants,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(merchants);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _merchants = merchants;
        _clock = clock;
    }

    public async Task<Result<MerchantBreakdownView>> HandleAsync(
        GetSpendingByMerchant request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var period = request.From is { } from && request.To is { } to
            ? new SpendingPeriod(from, to)

            : SpendingPeriod.MonthOf(DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime));

        var rows = await _receipts
            .ReadAsync(request.UserId, period.From, period.To, cancellationToken)
            .ConfigureAwait(false);

        var firstVisits = await _receipts
            .ReadMerchantFirstVisitsAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        var figures = Figures(rows);
        var top = Top(figures, request.Top);
        var arrivals = Arrivals(firstVisits, period, request.Top);

        var names = await ResolveNamesAsync(
                [.. top.Select(figure => figure.MerchantId).Concat(arrivals.Select(a => a.MerchantId))],
                cancellationToken)
            .ConfigureAwait(false);

        return new MerchantBreakdownView(
            period.From,
            period.To,
            SpendingReceiptRows.SingleCurrency(rows),
            rows.Sum(row => row.Total ?? decimal.Zero),
            rows.Count,
            rows.Count(row => row.Total is null),
            rows.Count(row => row.MerchantId is null),
            figures.Count,
            [
                .. top.Select(figure => new MerchantSpendingSlice(
                    figure.MerchantId,
                    names.GetValueOrDefault(figure.MerchantId),
                    figure.TotalSpent,
                    figure.Visits,
                    AverageBasket(figure))),
            ],
            [
                .. arrivals.Select(arrival => new NewMerchant(
                    arrival.MerchantId,
                    names.GetValueOrDefault(arrival.MerchantId),
                    arrival.FirstVisit)),
            ],
            firstVisits.Count(visit => visit.FirstVisit >= period.From && visit.FirstVisit <= period.To));
    }

    private static IReadOnlyList<MerchantFigures> Figures(IReadOnlyList<SpendingReceiptRow> rows) =>
    [
        .. rows
            .Where(row => row.MerchantId is not null)
            .GroupBy(row => row.MerchantId!.Value)
            .Select(group => new MerchantFigures(
                group.Key,
                group.Sum(row => row.Total ?? decimal.Zero),
                group.Count())),
    ];

    private static IReadOnlyList<MerchantFigures> Top(IReadOnlyList<MerchantFigures> figures, int top) =>
    [
        .. figures
            .OrderByDescending(figure => figure.TotalSpent)
            .ThenByDescending(figure => figure.Visits)
            .ThenBy(figure => figure.MerchantId.Value)
            .Take(top)
            .Concat(figures
                .OrderByDescending(figure => figure.Visits)
                .ThenByDescending(figure => figure.TotalSpent)
                .ThenBy(figure => figure.MerchantId.Value)
                .Take(top))
            .DistinctBy(figure => figure.MerchantId)
            .OrderByDescending(figure => figure.TotalSpent)
            .ThenByDescending(figure => figure.Visits)
            .ThenBy(figure => figure.MerchantId.Value),
    ];

    private static IReadOnlyList<MerchantFirstVisit> Arrivals(
        IReadOnlyList<MerchantFirstVisit> firstVisits,
        SpendingPeriod period,
        int top) =>
    [
        .. firstVisits
            .Where(visit => visit.FirstVisit >= period.From && visit.FirstVisit <= period.To)
            .OrderByDescending(visit => visit.FirstVisit)
            .ThenBy(visit => visit.MerchantId.Value)
            .Take(top),
    ];

    private static decimal AverageBasket(MerchantFigures figure) => Math.Round(
        figure.TotalSpent / figure.Visits,
        2,
        MidpointRounding.ToEven);

    private async Task<IReadOnlyDictionary<MerchantId, string>> ResolveNamesAsync(
        IReadOnlyList<MerchantId> ids,
        CancellationToken cancellationToken)
    {
        var merchants = await _merchants
            .ListByIdsAsync([.. ids.Distinct()], cancellationToken)
            .ConfigureAwait(false);

        return merchants.ToDictionary(merchant => merchant.Id, merchant => merchant.CanonicalName);
    }

    private sealed record MerchantFigures(MerchantId MerchantId, decimal TotalSpent, int Visits);
}
