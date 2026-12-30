using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Admin;

public interface IAdminMerchantReadModel
{
    public Task<AdminMerchantPage> ListAsync(
        AdminMerchantListCriteria criteria,
        CancellationToken cancellationToken = default);
}

public enum AdminMerchantFilter : byte
{
    All = 0,

    GeocodingFailures = 1,
}

public sealed record AdminMerchantListCriteria(
    AdminMerchantFilter Filter,
    string? Search,
    int Skip,
    int Take);

public sealed record AdminMerchantPage(IReadOnlyList<AdminMerchantRow> Rows, int TotalCount);

public sealed record AdminMerchantRow(
    MerchantId Id,
    string CanonicalName,
    string NormalisedKey,
    string? Address,
    string? PostalCode,
    string? City,
    string? CountryCode,
    MerchantGeocodeStatus GeocodeStatus,
    decimal? Latitude,
    decimal? Longitude,
    DateTimeOffset? GeocodedAtUtc,
    Guid? DefaultCategoryId,
    DateTimeOffset CreatedAtUtc,
    int ReceiptCount);
