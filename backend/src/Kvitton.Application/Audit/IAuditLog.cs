namespace Kvitton.Application.Audit;

public sealed record NewAuditLogEntry
{
    public const int MaxActionLength = 100;

    public const int MaxTargetTypeLength = 100;

    public const int MaxTargetIdLength = 100;

    public const int MaxDetailLength = 2000;

    public const int MaxActorEmailLength = 256;

    public const int MaxIpAddressLength = 45;

    private NewAuditLogEntry(
        Guid? actorUserId,
        string actorEmail,
        string action,
        string targetType,
        string targetId,
        string detail,
        string? ipAddress,
        DateTimeOffset occurredAtUtc)
    {
        ActorUserId = actorUserId;
        ActorEmail = actorEmail;
        Action = action;
        TargetType = targetType;
        TargetId = targetId;
        Detail = detail;
        IpAddress = ipAddress;
        OccurredAtUtc = occurredAtUtc;
    }

    public Guid? ActorUserId { get; }

    public string ActorEmail { get; }

    public string Action { get; }

    public string TargetType { get; }

    public string TargetId { get; }

    public string Detail { get; }

    public string? IpAddress { get; }

    public DateTimeOffset OccurredAtUtc { get; }

    public static NewAuditLogEntry For(
        string action,
        string targetType,
        string targetId,
        string detail,
        string actorEmail,
        DateTimeOffset occurredAtUtc,
        Guid? actorUserId = null,
        string? ipAddress = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetType);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetId);
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorEmail);

        return new NewAuditLogEntry(
            actorUserId,
            Clamp(actorEmail, MaxActorEmailLength),
            Clamp(action, MaxActionLength),
            Clamp(targetType, MaxTargetTypeLength),
            Clamp(targetId, MaxTargetIdLength),
            Clamp(detail, MaxDetailLength),
            string.IsNullOrWhiteSpace(ipAddress) ? null : Clamp(ipAddress, MaxIpAddressLength),
            occurredAtUtc.ToUniversalTime());
    }

    private static string Clamp(string value, int maxLength)
    {
        var trimmed = value.Trim();

        return trimmed.Length <= maxLength
            ? trimmed
            : string.Concat(trimmed.AsSpan(0, maxLength - 1), "…");
    }
}

public interface IAuditLog
{
    public void Add(NewAuditLogEntry entry);
}
