using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.ReceiptAnalysis;

public sealed record ReceiptAnalysisRequest
{
    public ReceiptAnalysisRequest(ReceiptId receiptId, Stream content, string contentType, int minimumAnalysisRevision = 0)
    {
        if (receiptId == default)
        {
            throw new ArgumentException(
                "An analysis request names the receipt it is for.",
                nameof(receiptId));
        }

        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        ReceiptId = receiptId;
        Content = content;
        ArgumentOutOfRangeException.ThrowIfNegative(minimumAnalysisRevision);
        ContentType = contentType;
        MinimumAnalysisRevision = minimumAnalysisRevision;
    }

    public ReceiptId ReceiptId { get; }

    public Stream Content { get; }

    public string ContentType { get; }

    public int MinimumAnalysisRevision { get; }
}
