using System.ComponentModel.DataAnnotations;

namespace Kvitton.Infrastructure.Identity;

public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    [EmailAddress]
    public string? AdminEmail { get; set; }

    public string? AdminPassword { get; set; }
}
