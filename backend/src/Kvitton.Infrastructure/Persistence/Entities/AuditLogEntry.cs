using Kvitton.Application.Audit;

namespace Kvitton.Infrastructure.Persistence.Entities;

public class AuditLogEntry
{
    public Guid Id { get; set; }

    public Guid? ActorUserId { get; set; }

    public string ActorEmail { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string TargetType { get; set; } = string.Empty;

    public string TargetId { get; set; } = string.Empty;

    public string Detail { get; set; } = string.Empty;

    public string? IpAddress { get; set; }

    public DateTimeOffset OccurredAtUtc { get; set; }
}
