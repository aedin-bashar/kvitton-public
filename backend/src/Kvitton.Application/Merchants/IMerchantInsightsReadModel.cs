using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Merchants;

public interface IMerchantInsightsReadModel
{
    public Task<MerchantSpendingSnapshot?> FindAsync(
        Guid userId,
        MerchantId merchantId,
        int usualItemLimit,
        CancellationToken cancellationToken = default,
        DateOnly? from = null,
        DateOnly? to = null);
}

public sealed record MerchantSpendingSnapshot(
    string Name,
    string? Address,
    string? PostalCode,
    string? City,
    string? CountryCode,
    string? CurrencyCode,
    decimal TotalSpent,
    int Visits,
    DateOnly? FirstVisit,
    DateOnly? LastVisit,
    IReadOnlyList<MerchantUsualItem> UsualItems);
