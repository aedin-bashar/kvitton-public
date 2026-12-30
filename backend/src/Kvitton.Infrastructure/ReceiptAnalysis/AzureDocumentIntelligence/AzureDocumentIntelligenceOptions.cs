using System.ComponentModel.DataAnnotations;

namespace Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

public sealed class AzureDocumentIntelligenceOptions
{
    public const string SectionName = "AzureDocumentIntelligence";

    public const string ReceiptModelId = "prebuilt-receipt";

    public string? Endpoint { get; set; }

    public string? ApiKey { get; set; }

    [Required]
    public string ModelId { get; set; } = ReceiptModelId;

    [Range(5, 300)]
    public int TimeoutSeconds { get; set; } = 60;
}
