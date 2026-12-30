using Kvitton.Application.Audit;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAuditLog : IAuditLog
{
    private readonly KvittonDbContext _context;

    public SqlAuditLog(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public void Add(NewAuditLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        _context.Set<AuditLogEntry>().Add(new AuditLogEntry
        {
            ActorUserId = entry.ActorUserId,
            ActorEmail = entry.ActorEmail,
            Action = entry.Action,
            TargetType = entry.TargetType,
            TargetId = entry.TargetId,
            Detail = entry.Detail,
            IpAddress = entry.IpAddress,
            OccurredAtUtc = entry.OccurredAtUtc,
        });
    }
}
