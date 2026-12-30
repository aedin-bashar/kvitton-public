using Kvitton.Application.ReceiptAnalysis;

namespace Kvitton.Application.Tests.ReceiptAnalysis;

public class ReceiptAnalysisResultTests
{
    private static readonly ExtractedReceipt Reading = new();

    [Fact]
    public void A_successful_reading_carries_what_was_read()
    {
        var result = ReceiptAnalysisResult.Succeeded(Reading, "op-1");

        Assert.Equal(ReceiptAnalysisOutcome.Succeeded, result.Outcome);
        Assert.True(result.IsSuccess);
        Assert.Same(Reading, result.Extraction);
        Assert.Equal("op-1", result.ProviderOperationId);
        Assert.Null(result.ErrorCode);
        Assert.Null(result.ErrorDetail);
    }

    [Fact]
    public void A_reading_that_found_nothing_is_still_a_success()
    {
        var result = ReceiptAnalysisResult.Succeeded(new ExtractedReceipt());

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Extraction);
        Assert.Empty(result.Extraction.Items);
        Assert.Null(result.Extraction.Total);
    }

    [Fact]
    public void A_success_cannot_be_empty_handed() =>
        Assert.Throws<ArgumentNullException>(() => ReceiptAnalysisResult.Succeeded(null!));

    [Fact]
    public void Every_failure_carries_no_reading_and_says_so()
    {
        foreach (var result in AllFailures())
        {
            Assert.False(result.IsSuccess);
            Assert.Null(result.Extraction);
            Assert.NotEqual(ReceiptAnalysisOutcome.Succeeded, result.Outcome);
        }
    }

    [Fact]
    public void The_four_failures_are_told_apart_by_their_outcome()
    {
        Assert.Equal(
            [
                ReceiptAnalysisOutcome.QuotaExhausted,
                ReceiptAnalysisOutcome.Throttled,
                ReceiptAnalysisOutcome.Unreadable,
                ReceiptAnalysisOutcome.ProviderError,
            ],
            AllFailures().Select(failure => failure.Outcome));
    }

    [Fact]
    public void A_failure_carries_what_the_processing_log_needs()
    {
        var result = ReceiptAnalysisResult.ProviderError(
            "InternalServerError",
            "The service returned 500.",
            "op-9");

        Assert.Equal("InternalServerError", result.ErrorCode);
        Assert.Equal("The service returned 500.", result.ErrorDetail);
        Assert.Equal("op-9", result.ProviderOperationId);
    }

    [Fact]
    public void A_failure_needs_no_code_no_detail_and_no_operation_id()
    {
        var result = ReceiptAnalysisResult.QuotaExhausted();

        Assert.Equal(ReceiptAnalysisOutcome.QuotaExhausted, result.Outcome);
        Assert.Null(result.ErrorCode);
        Assert.Null(result.ErrorDetail);
        Assert.Null(result.ProviderOperationId);
    }

    [Fact]
    public void There_are_exactly_the_five_outcomes_the_spec_names() =>
        Assert.Equal(
            [
                ReceiptAnalysisOutcome.Succeeded,
                ReceiptAnalysisOutcome.QuotaExhausted,
                ReceiptAnalysisOutcome.Throttled,
                ReceiptAnalysisOutcome.Unreadable,
                ReceiptAnalysisOutcome.ProviderError,
            ],
            Enum.GetValues<ReceiptAnalysisOutcome>());

    private static ReceiptAnalysisResult[] AllFailures() =>
        [
            ReceiptAnalysisResult.QuotaExhausted("403", "Free tier exhausted."),
            ReceiptAnalysisResult.Throttled("429", "Slow down."),
            ReceiptAnalysisResult.Unreadable("InvalidImage", "Not a receipt."),
            ReceiptAnalysisResult.ProviderError("500", "Something else."),
        ];
}
