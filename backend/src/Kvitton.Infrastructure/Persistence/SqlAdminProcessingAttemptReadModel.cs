using Kvitton.Application.Admin;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminProcessingAttemptReadModel : IAdminProcessingAttemptReadModel
{
    private readonly KvittonDbContext _context;

    public SqlAdminProcessingAttemptReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<AdminProcessingAttemptPage> ListAsync(
        AdminProcessingAttemptCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var window = Window(_context, criteria.ReceiptId, criteria.FromUtc, criteria.ToUtc);
        var matching = ApplyOutcome(window, criteria.Outcome);

        var totalCount = await matching.CountAsync(cancellationToken).ConfigureAwait(false);

        var rows = await Page(matching, criteria.Order, criteria.Skip, criteria.Take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var windowCounts = await window
            .GroupBy(attempt => attempt.Outcome)
            .Select(group => new AdminProcessingAttemptOutcomeCount(group.Key, group.Count()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new AdminProcessingAttemptPage(rows, totalCount, windowCounts);
    }

    internal static IQueryable<ReceiptProcessingAttempt> Window(
        KvittonDbContext context,
        Guid? receiptId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc)
    {
        ArgumentNullException.ThrowIfNull(context);

        var window = context.Set<ReceiptProcessingAttempt>().AsNoTracking();

        if (receiptId is { } wantedReceipt)
        {
            var wanted = new ReceiptId(wantedReceipt);
            window = window.Where(attempt => attempt.ReceiptId == wanted);
        }

        if (fromUtc is { } from)
        {
            window = window.Where(attempt => attempt.StartedAtUtc >= from);
        }

        if (toUtc is { } to)
        {
            window = window.Where(attempt => attempt.StartedAtUtc < to);
        }

        return window;
    }

    internal static IQueryable<ReceiptProcessingAttempt> ApplyOutcome(
        IQueryable<ReceiptProcessingAttempt> window,
        ProcessingAttemptOutcome? outcome)
    {
        ArgumentNullException.ThrowIfNull(window);

        return outcome is { } wanted
            ? window.Where(attempt => attempt.Outcome == wanted)
            : window;
    }

    internal static IQueryable<AdminProcessingAttemptRow> Page(
        IQueryable<ReceiptProcessingAttempt> matching,
        ReceiptListOrder order,
        int skip,
        int take)
    {
        ArgumentNullException.ThrowIfNull(matching);

        var ordered = order is ReceiptListOrder.OldestFirst
            ? matching.OrderBy(attempt => attempt.StartedAtUtc).ThenBy(attempt => attempt.Id)
            : matching
                .OrderByDescending(attempt => attempt.StartedAtUtc)
                .ThenByDescending(attempt => attempt.Id);

        return ordered
            .Skip(skip)
            .Take(take)
            .Select(attempt => new AdminProcessingAttemptRow(
                attempt.ReceiptId,
                attempt.AttemptNumber,
                attempt.Outcome,
                attempt.StartedAtUtc,
                attempt.FinishedAtUtc,
                attempt.DurationMs,
                attempt.ProviderOperationId,
                attempt.ErrorCode,
                attempt.QuotaReservationId));
    }
}
