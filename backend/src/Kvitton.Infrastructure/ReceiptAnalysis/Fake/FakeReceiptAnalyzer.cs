using System.Globalization;
using Kvitton.Application.ReceiptAnalysis;

namespace Kvitton.Infrastructure.ReceiptAnalysis.Fake;

public sealed class FakeReceiptAnalyzer : IReceiptAnalyzer
{
    public const string OperationIdPrefix = "fake-";

    public Task<ReceiptAnalysisResult> AnalyzeAsync(
        ReceiptAnalysisRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        cancellationToken.ThrowIfCancellationRequested();

        var extraction = SwedishSampleReceipts.For(request.ReceiptId);

        return Task.FromResult(
            ReceiptAnalysisResult.Succeeded(extraction, OperationId(request)));
    }

    private static string OperationId(ReceiptAnalysisRequest request) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{OperationIdPrefix}{request.ReceiptId.Value:n}");
}
