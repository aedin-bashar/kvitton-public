using Kvitton.Application.Admin;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminAuditReadModel : IAdminAuditReadModel
{
    private readonly KvittonDbContext _context;

    public SqlAdminAuditReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<AdminAuditPage> ListAsync(
        AdminAuditListCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var matching = Matching(_context, criteria.Search);

        var totalCount = await matching.CountAsync(cancellationToken).ConfigureAwait(false);

        var rows = await matching
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Skip(criteria.Skip)
            .Take(criteria.Take)
            .Select(entry => new AdminAuditRow(
                entry.Id,
                entry.OccurredAtUtc,
                entry.ActorEmail,
                entry.Action,
                entry.TargetType,
                entry.TargetId,
                entry.Detail,
                entry.IpAddress))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new AdminAuditPage(rows, totalCount);
    }

    internal static IQueryable<AuditLogEntry> Matching(KvittonDbContext context, string? search)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matching = context.Set<AuditLogEntry>().AsNoTracking();

        if (string.IsNullOrWhiteSpace(search))
        {
            return matching;
        }

        var term = search.Trim();

        return matching.Where(entry =>
            entry.Action.Contains(term)
            || entry.ActorEmail.Contains(term)
            || entry.TargetId.Contains(term));
    }
}
