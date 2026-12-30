using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

public interface IPlacesInsightsReadModel
{
    public Task<IReadOnlyList<PlaceReceiptRow>> ReadAsync(
        Guid userId,
        CancellationToken cancellationToken = default,
        DateOnly? from = null,
        DateOnly? to = null);
}

public sealed record PlaceReceiptRow(
    ReceiptId ReceiptId,
    MerchantId? MerchantId,
    DateOnly? Date,
    decimal? Total,
    string? CurrencyCode);
