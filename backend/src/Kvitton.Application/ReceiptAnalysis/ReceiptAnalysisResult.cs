using Kvitton.Domain.Receipts;

namespace Kvitton.Application.ReceiptAnalysis;

public enum ReceiptAnalysisOutcome
{
    Succeeded = 0,

    QuotaExhausted = 1,

    Throttled = 2,

    Unreadable = 3,

    ProviderError = 4,
}

public sealed record ReceiptAnalysisResult
{
    private ReceiptAnalysisResult(
        ReceiptAnalysisOutcome outcome,
        ExtractedReceipt? extraction,
        string? providerOperationId,
        string? errorCode,
        string? errorDetail)
    {
        Outcome = outcome;
        Extraction = extraction;
        ProviderOperationId = providerOperationId;
        ErrorCode = errorCode;
        ErrorDetail = errorDetail;
    }

    public ReceiptAnalysisOutcome Outcome { get; }

    public ExtractedReceipt? Extraction { get; }

    public string? ProviderOperationId { get; }

    public string? ErrorCode { get; }

    public string? ErrorDetail { get; }

    public bool IsSuccess => Outcome is ReceiptAnalysisOutcome.Succeeded;

    public static ReceiptAnalysisResult Succeeded(
        ExtractedReceipt extraction,
        string? providerOperationId = null)
    {
        ArgumentNullException.ThrowIfNull(extraction);

        return new ReceiptAnalysisResult(
            ReceiptAnalysisOutcome.Succeeded,
            extraction,
            providerOperationId,
            errorCode: null,
            errorDetail: null);
    }

    public static ReceiptAnalysisResult QuotaExhausted(
        string? errorCode = null,
        string? errorDetail = null,
        string? providerOperationId = null) =>
        Failure(
            ReceiptAnalysisOutcome.QuotaExhausted,
            errorCode,
            errorDetail,
            providerOperationId);

    public static ReceiptAnalysisResult Throttled(
        string? errorCode = null,
        string? errorDetail = null,
        string? providerOperationId = null) =>
        Failure(
            ReceiptAnalysisOutcome.Throttled,
            errorCode,
            errorDetail,
            providerOperationId);

    public static ReceiptAnalysisResult Unreadable(
        string? errorCode = null,
        string? errorDetail = null,
        string? providerOperationId = null) =>
        Failure(
            ReceiptAnalysisOutcome.Unreadable,
            errorCode,
            errorDetail,
            providerOperationId);

    public static ReceiptAnalysisResult ProviderError(
        string? errorCode = null,
        string? errorDetail = null,
        string? providerOperationId = null) =>
        Failure(
            ReceiptAnalysisOutcome.ProviderError,
            errorCode,
            errorDetail,
            providerOperationId);

    public override string ToString() =>
        IsSuccess
            ? $"Succeeded({Extraction!.Items.Count} item(s))"
            : $"{Outcome}({ErrorCode ?? "no code"})";

    private static ReceiptAnalysisResult Failure(
        ReceiptAnalysisOutcome outcome,
        string? errorCode,
        string? errorDetail,
        string? providerOperationId) =>
        new(outcome, extraction: null, providerOperationId, errorCode, errorDetail);
}
