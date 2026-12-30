using System.ComponentModel.DataAnnotations;

namespace Kvitton.Infrastructure.ReceiptAnalysis;

public enum ReceiptAnalysisProvider
{
    Fake = 0,

    AzureDocumentIntelligence = 1,

    DocumentAI = 2,
}

public sealed class ReceiptAnalysisOptions
{
    public const string SectionName = "ReceiptAnalysis";

    [EnumDataType(typeof(ReceiptAnalysisProvider))]
    public ReceiptAnalysisProvider Provider { get; set; } = ReceiptAnalysisProvider.Fake;
}
