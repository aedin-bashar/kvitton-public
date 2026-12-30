namespace Kvitton.Application.ReceiptAnalysis;

public interface IReceiptAnalyzer
{
    public Task<ReceiptAnalysisResult> AnalyzeAsync(
        ReceiptAnalysisRequest request,
        CancellationToken cancellationToken = default);
}
