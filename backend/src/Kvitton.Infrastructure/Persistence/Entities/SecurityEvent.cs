namespace Kvitton.Infrastructure.Persistence.Entities;

public sealed class SecurityEvent
{
    public const int RetentionDays = 180;

    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public Guid? BrowserId { get; set; }
    public string? DeviceLabel { get; set; }
    public DateTimeOffset AtUtc { get; set; }
}
