using System.ComponentModel.DataAnnotations;

namespace Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;

public sealed class DocumentAIOptions
{
    public const string SectionName = "DocumentAI";

    [Required]
    public string BaseUrl { get; set; } = "http://127.0.0.1:8000";

    [Range(5, 300)]
    public int TimeoutSeconds { get; set; } = 120;

    public string? Username { get; set; }

    public string? Password { get; set; }
}
