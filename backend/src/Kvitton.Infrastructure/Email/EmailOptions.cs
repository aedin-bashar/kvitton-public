using System.ComponentModel.DataAnnotations;

namespace Kvitton.Infrastructure.Email;

public enum EmailProvider
{
    Log,

    Smtp,

    File,
}

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    [Required]
    public EmailProvider? Provider { get; set; }

    [Required]
    [EmailAddress]
    public string From { get; set; } = string.Empty;

    [Required]
    [Url]
    public string AppBaseUrl { get; set; } = string.Empty;

    public string? SmtpHost { get; set; }

    [Range(1, 65535)]
    public int? SmtpPort { get; set; }

    public bool UseStartTls { get; set; } = true;

    public string? UserName { get; set; }

    public string? Password { get; set; }

    public string? FileDirectory { get; set; }
}
