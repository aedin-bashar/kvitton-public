using Kvitton.Application.Admin;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminMerchantReadModel : IAdminMerchantReadModel
{
    private readonly KvittonDbContext _context;

    public SqlAdminMerchantReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<AdminMerchantPage> ListAsync(
        AdminMerchantListCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var matching = Matching(_context, criteria.Filter, criteria.Search);

        var totalCount = await matching.CountAsync(cancellationToken).ConfigureAwait(false);

        var rows = await Page(_context, matching, criteria.Skip, criteria.Take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var mapped = rows
            .Select(row => new AdminMerchantRow(
                row.Id,
                row.CanonicalName,
                row.NormalisedKey,
                row.Address,
                row.PostalCode,
                row.City,
                row.Country?.Value,
                row.GeocodeStatus,
                row.Latitude,
                row.Longitude,
                row.GeocodedAtUtc,
                row.DefaultCategoryId?.Value,
                row.CreatedAtUtc,
                row.ReceiptCount))
            .ToArray();

        return new AdminMerchantPage(mapped, totalCount);
    }

    internal static IQueryable<Merchant> Matching(
        KvittonDbContext context,
        AdminMerchantFilter filter,
        string? search)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matching = context.Merchants.AsNoTracking();

        if (filter is AdminMerchantFilter.GeocodingFailures)
        {
            matching = matching.Where(merchant =>
                merchant.GeocodeStatus == MerchantGeocodeStatus.NotFound
                || merchant.GeocodeStatus == MerchantGeocodeStatus.Failed);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();

            matching = matching.Where(merchant => merchant.CanonicalName.Contains(term));
        }

        return matching;
    }

    internal static IQueryable<AdminMerchantProjection> Page(
        KvittonDbContext context,
        IQueryable<Merchant> matching,
        int skip,
        int take)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(matching);

        return matching
            .OrderBy(merchant => merchant.CanonicalName)
            .ThenBy(merchant => merchant.Id)
            .Skip(skip)
            .Take(take)
            .Select(merchant => new AdminMerchantProjection
            {
                Id = merchant.Id,
                CanonicalName = merchant.CanonicalName,
                NormalisedKey = merchant.NormalisedKey,
                Address = merchant.Address,
                PostalCode = merchant.PostalCode,
                City = merchant.City,
                Country = merchant.Country,
                GeocodeStatus = merchant.GeocodeStatus,
                Latitude = merchant.Latitude,
                Longitude = merchant.Longitude,
                GeocodedAtUtc = merchant.GeocodedAtUtc,
                DefaultCategoryId = merchant.DefaultCategoryId,
                CreatedAtUtc = merchant.CreatedAtUtc,
                ReceiptCount = context.Receipts.Count(receipt => receipt.MerchantId == merchant.Id),
            });
    }
}

internal sealed class AdminMerchantProjection
{
    public MerchantId Id { get; init; }

    public string CanonicalName { get; init; } = string.Empty;

    public string NormalisedKey { get; init; } = string.Empty;

    public string? Address { get; init; }

    public string? PostalCode { get; init; }

    public string? City { get; init; }

    public CountryCode? Country { get; init; }

    public MerchantGeocodeStatus GeocodeStatus { get; init; }

    public decimal? Latitude { get; init; }

    public decimal? Longitude { get; init; }

    public DateTimeOffset? GeocodedAtUtc { get; init; }

    public CategoryId? DefaultCategoryId { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public int ReceiptCount { get; init; }
}
