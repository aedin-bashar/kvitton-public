using System.Net;
using Azure;
using Kvitton.Application.ReceiptAnalysis;

namespace Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

internal sealed class AzureDocumentIntelligenceExceptionMapper
    : IAzureDocumentIntelligenceExceptionMapper
{
    private static readonly HashSet<string> UnreadableCodes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "InvalidContent",
            "InvalidImage",
            "InvalidContentDimensions",
            "InvalidContentLength",
            "UnsupportedContent",
            "UnsupportedMediaType",
        };

    private static readonly HashSet<string> ThrottledCodes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "429",
            "TooManyRequests",
        };

    private static readonly string[] ExhaustionMarkers = ["out of call volume", "quota"];

    public ReceiptAnalysisOutcome Map(RequestFailedException exception)
    {
        if (exception is null)
        {
            return ReceiptAnalysisOutcome.ProviderError;
        }

        var code = exception.ErrorCode ?? string.Empty;

        if (UnreadableCodes.Contains(code))
        {
            return ReceiptAnalysisOutcome.Unreadable;
        }

        if (ThrottledCodes.Contains(code))
        {
            return ReceiptAnalysisOutcome.Throttled;
        }

        return exception.Status switch
        {
            (int)HttpStatusCode.TooManyRequests => ReceiptAnalysisOutcome.Throttled,

            (int)HttpStatusCode.Forbidden when ReportsExhaustion(exception) =>
                ReceiptAnalysisOutcome.QuotaExhausted,

            _ => ReceiptAnalysisOutcome.ProviderError,
        };
    }

    private static bool ReportsExhaustion(RequestFailedException exception) =>
        Array.Exists(
            ExhaustionMarkers,
            marker => exception.Message.Contains(marker, StringComparison.OrdinalIgnoreCase));
}
