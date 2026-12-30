using System.ComponentModel.DataAnnotations;

namespace Kvitton.Api.RateLimiting;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    [Range(1, 10_000)]
    public int AuthPermitPerMinute { get; set; } = 30;

    [Range(1, 10_000)]
    public int EmailPermitPerHour { get; set; } = 10;

    [Range(1, 10_000)]
    public int UploadPermitPerHour { get; set; } = 60;

    [Range(1, 10_000)]
    public int ExportPermitPerHour { get; set; } = 20;
}
