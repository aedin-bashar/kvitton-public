using Azure;
using Kvitton.Application.ReceiptAnalysis;

namespace Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

internal interface IAzureDocumentIntelligenceExceptionMapper
{
    public ReceiptAnalysisOutcome Map(RequestFailedException exception);
}
