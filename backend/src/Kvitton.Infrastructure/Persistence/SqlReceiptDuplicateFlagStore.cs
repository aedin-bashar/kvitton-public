using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlReceiptDuplicateFlagStore : IReceiptDuplicateFlagStore
{
    private readonly KvittonDbContext _context;

    public SqlReceiptDuplicateFlagStore(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public void Add(NewDuplicateFlag flag)
    {
        ArgumentNullException.ThrowIfNull(flag);

        _context.Set<ReceiptDuplicateFlag>().Add(new ReceiptDuplicateFlag
        {
            ReceiptId = flag.ReceiptId,
            MatchedReceiptId = flag.MatchedReceiptId,
            MatchKind = flag.Kind,
            Score = flag.Score,
            DetectedAtUtc = flag.DetectedAtUtc,
            Resolution = flag.Resolution,
            ResolvedAtUtc = flag.ResolvedAtUtc,
        });
    }

    public async Task<IReadOnlyList<ReceiptId>> ListMatchedAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default) =>
        await MatchedBy(_context, receiptId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<DuplicateFlag>> ListAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default) =>
        await FiledAgainst(_context, receiptId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<DuplicateFlagOutcome> ResolveAsync(
        ReceiptId receiptId,
        ReceiptId matchedReceiptId,
        DuplicateResolution resolution,
        DateTimeOffset resolvedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var flag = await PairOf(_context, receiptId, matchedReceiptId)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (flag is null)
        {
            return DuplicateFlagOutcome.NotFlagged;
        }

        if (flag.Resolution is not DuplicateResolution.Pending)
        {
            return DuplicateFlagOutcome.AlreadyResolved;
        }

        flag.Resolution = resolution;
        flag.ResolvedAtUtc = resolvedAtUtc;

        return DuplicateFlagOutcome.Resolved;
    }

    internal static IQueryable<DuplicateFlag> FiledAgainst(
        KvittonDbContext context,
        ReceiptId receiptId)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context
            .Set<ReceiptDuplicateFlag>()
            .AsNoTracking()
            .Where(flag => flag.ReceiptId == receiptId)
            .OrderByDescending(flag => flag.Score)
            .ThenByDescending(flag => flag.DetectedAtUtc)
            .Select(flag => new DuplicateFlag(
                flag.MatchedReceiptId,
                flag.MatchKind,
                flag.Score,
                flag.DetectedAtUtc,
                flag.Resolution,
                flag.ResolvedAtUtc));
    }

    internal static IQueryable<ReceiptDuplicateFlag> PairOf(
        KvittonDbContext context,
        ReceiptId receiptId,
        ReceiptId matchedReceiptId)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context
            .Set<ReceiptDuplicateFlag>()
            .Where(flag =>
                flag.ReceiptId == receiptId &&
                flag.MatchedReceiptId == matchedReceiptId);
    }

    internal static IQueryable<ReceiptId> MatchedBy(KvittonDbContext context, ReceiptId receiptId)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context
            .Set<ReceiptDuplicateFlag>()
            .AsNoTracking()
            .Where(flag => flag.ReceiptId == receiptId)
            .Select(flag => flag.MatchedReceiptId);
    }
}
