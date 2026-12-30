using System.Globalization;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Search;

internal sealed class SearchReceiptsHandler : IRequestHandler<SearchReceipts, Result<SearchResults>>
{
    private const decimal LargestPlausibleTotal = 1_000_000_000m;

    private readonly ISearchReadModel _search;
    private readonly IMerchantRepository _merchants;

    public SearchReceiptsHandler(ISearchReadModel search, IMerchantRepository merchants)
    {
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(merchants);

        _search = search;
        _merchants = merchants;
    }

    public async Task<Result<SearchResults>> HandleAsync(
        SearchReceipts request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var term = request.Query.Trim();
        var cap = SearchReceipts.MaxResultsPerGroup;

        var merchantRows = await _search
            .SearchMerchantsAsync(request.UserId, term, cancellationToken)
            .ConfigureAwait(false);

        var itemRows = await _search
            .SearchItemsAsync(request.UserId, term, cap + 1, cancellationToken)
            .ConfigureAwait(false);

        var window = AmountWindow(term);

        IReadOnlyList<ReceiptSearchRow> receiptRows = window is { } money
            ? await _search
                .SearchReceiptsByTotalAsync(
                    request.UserId,
                    money.Min,
                    money.Max,
                    cap + 1,
                    cancellationToken)
                .ConfigureAwait(false)
            : [];

        var names = await ResolveNamesAsync(itemRows, receiptRows, cancellationToken)
            .ConfigureAwait(false);

        var (merchants, moreMerchants) = FoldMerchants(merchantRows, cap);

        var items = itemRows
            .Take(cap)
            .Select(row => new ItemSearchHit(
                row.ReceiptId.Value,
                row.Description,
                Name(names, row.MerchantId),
                row.Date,
                ItemLines.UnitPriceOf(row.UnitPrice, row.Quantity, row.TotalPrice),
                row.TotalPrice,
                row.CurrencyCode))
            .ToArray();

        var receipts = receiptRows
            .Take(cap)
            .Select(row => new ReceiptSearchHit(
                row.ReceiptId.Value,
                Name(names, row.MerchantId),
                row.Status,
                row.Date,
                row.Total,
                row.CurrencyCode))
            .ToArray();

        return new SearchResults(
            term,
            merchants,
            moreMerchants,
            items,
            itemRows.Count > cap,
            receipts,
            receiptRows.Count > cap);
    }

    internal static (decimal Min, decimal Max)? AmountWindow(string term)
    {
        var normalised = term.Replace(',', '.');

        if (!decimal.TryParse(
                normalised,
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var value)
            || value < decimal.Zero
            || value > LargestPlausibleTotal)
        {
            return null;
        }

        return normalised.Contains('.', StringComparison.Ordinal)
            ? (value, value + 0.01m)
            : (value, value + 1m);
    }

    private static (IReadOnlyList<MerchantSearchHit> Hits, bool More) FoldMerchants(
        IReadOnlyList<MerchantSearchRow> rows,
        int cap)
    {
        var grouped = rows
            .GroupBy(row => row.MerchantId)
            .Select(group =>
            {
                var dates = group
                    .Where(row => row.Date is not null)
                    .Select(row => row.Date!.Value)
                    .ToArray();

                return new MerchantSearchHit(
                    group.Key.Value,
                    group.Select(row => row.Name).First(),
                    group.Select(row => row.City).FirstOrDefault(city => city is not null),
                    group.Count(),
                    group.Sum(row => row.Total ?? decimal.Zero),
                    ItemLines.SingleCurrency(group.Select(row => row.CurrencyCode)),
                    dates.Length == 0 ? null : dates.Max());
            })
            .OrderByDescending(hit => hit.Visits)
            .ThenByDescending(hit => hit.TotalSpent)
            .ThenBy(hit => hit.Name, StringComparer.Ordinal)
            .ThenBy(hit => hit.MerchantId)
            .ToArray();

        return (grouped.Take(cap).ToArray(), grouped.Length > cap);
    }

    private async Task<IReadOnlyDictionary<MerchantId, string>> ResolveNamesAsync(
        IReadOnlyList<ItemSearchRow> items,
        IReadOnlyList<ReceiptSearchRow> receipts,
        CancellationToken cancellationToken)
    {
        var ids = items
            .Select(row => row.MerchantId)
            .Concat(receipts.Select(row => row.MerchantId))
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();

        if (ids.Length == 0)
        {
            return new Dictionary<MerchantId, string>();
        }

        var merchants = await _merchants
            .ListByIdsAsync(ids, cancellationToken)
            .ConfigureAwait(false);

        return merchants.ToDictionary(merchant => merchant.Id, merchant => merchant.CanonicalName);
    }

    private static string? Name(
        IReadOnlyDictionary<MerchantId, string> names,
        MerchantId? merchantId) =>
        merchantId is { } id && names.TryGetValue(id, out var name) ? name : null;
}
