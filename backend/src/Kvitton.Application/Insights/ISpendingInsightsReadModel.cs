using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

public interface ISpendingInsightsReadModel
{
    public Task<IReadOnlyList<SpendingReceiptRow>> ReadAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    public Task<DateOnly?> ReadEarliestDateAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<MerchantFirstVisit>> ReadMerchantFirstVisitsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}

public sealed record MerchantFirstVisit(MerchantId MerchantId, DateOnly FirstVisit);

public sealed record SpendingReceiptRow(
    ReceiptId ReceiptId,
    DateOnly Date,
    decimal? Total,
    string? CurrencyCode,
    CategoryId? CategoryId,
    MerchantId? MerchantId,
    TimeOnly? Time = null);

internal static class SpendingReceiptRows
{
    public static string? SingleCurrency(IReadOnlyList<SpendingReceiptRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var codes = rows
            .Select(row => row.CurrencyCode)
            .Where(code => code is not null)
            .Select(code => code!)
            .Distinct(StringComparer.Ordinal)
            .Take(2)
            .ToArray();

        return codes.Length == 1 ? codes[0] : null;
    }
}
