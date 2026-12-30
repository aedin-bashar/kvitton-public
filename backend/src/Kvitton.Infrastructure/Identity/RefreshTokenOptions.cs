using System.ComponentModel.DataAnnotations;

namespace Kvitton.Infrastructure.Identity;

public sealed class RefreshTokenOptions
{
    public const string SectionName = "RefreshToken";

    [Range(1, 365)]
    public int PersistentDays { get; set; } = 30;

    [Range(1, 168)]
    public int SessionHours { get; set; } = 12;
}
