using Kvitton.Application.ReceiptAnalysis;

namespace Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;

internal interface IDocumentAIReceiptMapper
{
    public ExtractedReceipt Map(DocumentAIResponse response);
}
