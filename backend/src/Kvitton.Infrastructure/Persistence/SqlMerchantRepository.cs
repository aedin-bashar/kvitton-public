using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlMerchantRepository : IMerchantRepository
{
    private readonly KvittonDbContext _context;

    public SqlMerchantRepository(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<Merchant?> FindByKeyAsync(
        string normalisedKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(normalisedKey);

        var staged = _context.Merchants.Local.FirstOrDefault(
            merchant => string.Equals(merchant.NormalisedKey, normalisedKey, StringComparison.Ordinal));

        if (staged is not null)
        {
            return staged;
        }

        return await _context.Merchants
            .FirstOrDefaultAsync(
                merchant => merchant.NormalisedKey == normalisedKey,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Merchant>> ListByIdsAsync(
        IReadOnlyCollection<MerchantId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        if (ids.Count == 0)
        {
            return [];
        }

        return await _context.Merchants
            .AsNoTracking()
            .Where(merchant => ids.Contains(merchant.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public void Add(Merchant merchant)
    {
        ArgumentNullException.ThrowIfNull(merchant);

        _context.Merchants.Add(merchant);
    }

    public async Task<IReadOnlyList<Merchant>> FindPendingGeocodingAsync(
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        var queue = await PendingGeocoding(_context, batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (queue.Count == batchSize)
        {
            return queue;
        }

        // Legacy misses can be retried once with a more specific query.
        var candidates = _context.Merchants
            .Where(m => m.GeocodeStatus == MerchantGeocodeStatus.NotFound
                && m.GeocodedAtUtc == null
                && ((m.PostalCode == null && m.City == null && m.Address != null
                        && EF.Functions.Like(m.Address, "%[0-9][0-9][0-9]%[0-9][0-9] %"))
                    || (m.PostalCode != null && m.City != null
                        && (m.Address == null || !EF.Functions.Like(m.Address, "%[0-9]")))))
            .OrderBy(m => m.CreatedAtUtc)
            .ThenBy(m => m.Id);

        await foreach (var merchant in candidates.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (merchant.CanStructureAddress() || merchant.CanRetryNamedLocation() || merchant.CanRetryPostalShop())
            {
                queue.Add(merchant);
                if (queue.Count == batchSize)
                {
                    break;
                }
            }
        }

        return queue;
    }

    internal static IQueryable<Merchant> PendingGeocoding(KvittonDbContext context, int limit)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        return context.Merchants
            .Where(merchant =>
                merchant.GeocodeStatus == MerchantGeocodeStatus.NotAttempted
                || merchant.GeocodeStatus == MerchantGeocodeStatus.Failed)
            .Where(merchant =>
                merchant.Address != null || merchant.PostalCode != null || merchant.City != null)
            .OrderBy(merchant => merchant.CreatedAtUtc)
            .ThenBy(merchant => merchant.Id)
            .Take(limit);
    }
}
