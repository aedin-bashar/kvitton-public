using Azure.AI.DocumentIntelligence;
using Kvitton.Application.ReceiptAnalysis;

namespace Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

internal interface IAzureReceiptMapper
{
    public ExtractedReceipt Map(AnalyzeResult result);
}
