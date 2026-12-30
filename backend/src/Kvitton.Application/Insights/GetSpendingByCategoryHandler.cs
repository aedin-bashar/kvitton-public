using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Insights;

internal sealed class GetSpendingByCategoryHandler
    : IRequestHandler<GetSpendingByCategory, Result<CategoryBreakdownView>>
{
    private readonly ISpendingInsightsReadModel _receipts;
    private readonly ICategoryRepository _categories;
    private readonly IClock _clock;

    public GetSpendingByCategoryHandler(
        ISpendingInsightsReadModel receipts,
        ICategoryRepository categories,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _categories = categories;
        _clock = clock;
    }

    public async Task<Result<CategoryBreakdownView>> HandleAsync(
        GetSpendingByCategory request,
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

        var totalSpent = current.Sum(row => row.Total ?? decimal.Zero);

        var names = await ResolveNamesAsync(request.UserId, cancellationToken).ConfigureAwait(false);

        return new CategoryBreakdownView(
            period.From,
            period.To,
            previous.From,
            previous.To,

            SpendingReceiptRows.SingleCurrency(rows),
            totalSpent,
            current.Count,
            current.Count(row => row.Total is null),
            Slices(current, earlier, totalSpent, names));
    }

    private static IReadOnlyList<SpendingReceiptRow> Within(
        IReadOnlyList<SpendingReceiptRow> rows,
        SpendingPeriod period) =>
    [
        .. rows.Where(row => row.Date >= period.From && row.Date <= period.To),
    ];

    private static IReadOnlyList<CategorySpendingSlice> Slices(
        IReadOnlyList<SpendingReceiptRow> current,
        IReadOnlyList<SpendingReceiptRow> earlier,
        decimal totalSpent,
        IReadOnlyDictionary<CategoryId, Category> names)
    {
        var ids = current
            .Select(row => row.CategoryId)
            .Concat(earlier.Select(row => row.CategoryId))
            .Distinct();

        return
        [
            .. ids
                .Select(id => Slice(
                    id,
                    Figures(current, id),
                    Figures(earlier, id),
                    totalSpent,
                    names))
                .OrderByDescending(slice => slice.TotalSpent)
                .ThenBy(slice => slice.CategoryId is null ? 1 : 0)
                .ThenBy(slice => slice.Key, StringComparer.Ordinal)
                .ThenBy(slice => slice.CategoryId?.Value),
        ];
    }

    private static (decimal Total, int Count) Figures(
        IReadOnlyList<SpendingReceiptRow> rows,
        CategoryId? id)
    {
        var mine = rows.Where(row => row.CategoryId == id).ToArray();

        return (mine.Sum(row => row.Total ?? decimal.Zero), mine.Length);
    }

    private static CategorySpendingSlice Slice(
        CategoryId? id,
        (decimal Total, int Count) now,
        (decimal Total, int Count) before,
        decimal totalSpent,
        IReadOnlyDictionary<CategoryId, Category> names)
    {
        var category = id is { } known ? names.GetValueOrDefault(known) : null;

        return new CategorySpendingSlice(
            id,
            category?.Key,
            category?.NameSv,
            category?.NameEn,
            category?.IconName,
            category?.ColorHex,
            now.Total,
            now.Count,
            Share(now.Total, totalSpent),
            before.Total,
            before.Count,
            now.Total - before.Total,
            Change(now.Total, before.Total));
    }

    private async Task<IReadOnlyDictionary<CategoryId, Category>> ResolveNamesAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var categories = await _categories
            .ListForAsync(userId, includeRetired: true, cancellationToken)
            .ConfigureAwait(false);

        return categories.ToDictionary(category => category.Id);
    }

    private static decimal? Share(decimal total, decimal totalSpent) =>
        totalSpent == decimal.Zero
            ? null
            : Math.Round(total / totalSpent * 100m, 1, MidpointRounding.ToEven);

    private static decimal? Change(decimal total, decimal previousTotal) =>
        previousTotal == decimal.Zero
            ? null
            : Math.Round((total - previousTotal) / previousTotal * 100m, 1, MidpointRounding.ToEven);
}
