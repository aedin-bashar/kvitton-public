namespace Kvitton.Infrastructure.Persistence.Entities;

public class RefreshToken
{
    public Guid Id { get; set; }

    public Guid? SessionKey { get; set; }

    public Guid UserId { get; set; }

    public byte[] TokenHash { get; set; } = [];

    public DateTimeOffset ExpiresAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public string CreatedByIp { get; set; } = string.Empty;

    public DateTimeOffset? RevokedAtUtc { get; set; }

    public Guid? ReplacedByTokenId { get; set; }

    public string? DeviceLabel { get; set; }

    public bool IsPersistent { get; set; }
}
