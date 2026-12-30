using System.ComponentModel.DataAnnotations;

namespace Kvitton.Infrastructure.Identity;

public sealed class KvittonIdentityOptions
{
    public const string SectionName = "Identity";

    public bool RequireConfirmedEmail { get; set; } = true;

    [Range(1, 20)]
    public int MaxFailedAttempts { get; set; } = 5;

    [Range(1, 1440)]
    public int LockoutMinutes { get; set; } = 15;
}
