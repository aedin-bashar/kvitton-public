using Kvitton.Application.Warranties;
using Kvitton.Domain.Warranties;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlWarrantyRepository : IWarrantyRepository
{
    private readonly KvittonDbContext _context;

    public SqlWarrantyRepository(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public void Add(WarrantyTracking warranty) => _context.WarrantyTrackings.Add(warranty);

    public async Task<WarrantyTracking?> FindOwnedAsync(
        WarrantyTrackingId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await _context.WarrantyTrackings

            .Where(warranty => warranty.Id == id && warranty.UserId == userId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<WarrantyTracking>> ListForAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await _context.WarrantyTrackings
            .AsNoTracking()
            .Where(warranty => warranty.UserId == userId)
            .OrderBy(warranty => warranty.ExpiresOn)
            .ThenBy(warranty => warranty.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<WarrantyTracking>> ListPendingReminderAsync(
        Guid userId,
        DateOnly asOf,
        int leadDays,
        CancellationToken cancellationToken = default)
    {
        var cutoff = asOf.AddDays(leadDays);

        return await _context.WarrantyTrackings

            .Where(warranty =>
                warranty.UserId == userId
                && warranty.ReminderSentAtUtc == null
                && warranty.ExpiresOn >= asOf
                && warranty.ExpiresOn <= cutoff)
            .OrderBy(warranty => warranty.ExpiresOn)
            .ThenBy(warranty => warranty.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public void Remove(WarrantyTracking warranty) => _context.WarrantyTrackings.Remove(warranty);
}
