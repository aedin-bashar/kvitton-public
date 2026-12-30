using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

public interface IItemInsightsReadModel
{
    public Task<IReadOnlyList<ItemLineRow>> ReadAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<ItemPriceRow>> ReadPriceHistoryAsync(
        Guid userId,
        string normalisedName,
        MerchantId? merchantId,
        CancellationToken cancellationToken = default,
        DateOnly? from = null,
        DateOnly? to = null);
}

public sealed record ItemLineRow(
    ReceiptId ReceiptId,
    string? NormalisedName,
    string Description,
    DateOnly Date,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? TotalPrice,
    string? CurrencyCode);

public sealed record ItemPriceRow(
    string Description,
    MerchantId? MerchantId,
    DateOnly Date,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? TotalPrice,
    string? CurrencyCode);

internal static class ItemLines
{
    public static decimal? UnitPriceOf(decimal? unitPrice, decimal? quantity, decimal? totalPrice)
    {
        if (unitPrice is { } printed)
        {
            return printed;
        }

        return totalPrice is { } total && quantity is > decimal.Zero
            ? Math.Round(total / quantity.Value, 2, MidpointRounding.ToEven)
            : null;
    }

    public static string? SingleCurrency(IEnumerable<string?> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);

        var distinct = codes
            .Where(code => code is not null)
            .Select(code => code!)
            .Distinct(StringComparer.Ordinal)
            .Take(2)
            .ToArray();

        return distinct.Length == 1 ? distinct[0] : null;
    }
}
