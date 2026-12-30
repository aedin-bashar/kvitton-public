using Kvitton.Application.Retention;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlExpiredDataCleaner : IExpiredDataCleaner
{
    internal const int TokenRetentionGraceDays = 7;

    private readonly KvittonDbContext _context;

    public SqlExpiredDataCleaner(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<ExpiredDataPurge> PurgeAsync(
        DateTimeOffset nowUtc,
        DateTimeOffset receiptsSoftDeletedBeforeUtc,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        var expired = _context.Receipts
            .IgnoreQueryFilters()
            .Where(receipt =>
                receipt.DeletedAtUtc != null &&
                receipt.DeletedAtUtc < receiptsSoftDeletedBeforeUtc);

        await _context.Set<ReceiptDuplicateFlag>()
            .Where(flag =>
                expired.Any(receipt => receipt.Id == flag.ReceiptId) ||
                expired.Any(receipt => receipt.Id == flag.MatchedReceiptId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        var doomed = await expired.ToListAsync(cancellationToken).ConfigureAwait(false);

        _context.Receipts.RemoveRange(doomed);

        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var securityCutoff = nowUtc.AddDays(-SecurityEvent.RetentionDays);
        await _context.SecurityEvents.Where(e => e.AtUtc < securityCutoff)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        var tokenExpiredBeforeUtc = nowUtc.AddDays(-TokenRetentionGraceDays);

        var refreshTokensErased = await _context.Set<RefreshToken>()
            .Where(token => token.ExpiresAtUtc < tokenExpiredBeforeUtc)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return new ExpiredDataPurge(doomed.Count, refreshTokensErased);
    }
}
