using Azure;
using Azure.AI.DocumentIntelligence;
using Kvitton.Application.ReceiptAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

public sealed class AzureReceiptAnalyzer : IReceiptAnalyzer
{
    public const string TimeoutErrorCode = "ProviderTimeout";

    private const int MaxErrorDetailLength = 400;

    private readonly DocumentIntelligenceClient _client;
    private readonly IAzureReceiptMapper _mapper;
    private readonly IAzureDocumentIntelligenceExceptionMapper _exceptions;
    private readonly AzureDocumentIntelligenceOptions _options;
    private readonly ILogger<AzureReceiptAnalyzer> _logger;

    internal AzureReceiptAnalyzer(
        DocumentIntelligenceClient client,
        IAzureReceiptMapper mapper,
        IAzureDocumentIntelligenceExceptionMapper exceptions,
        IOptions<AzureDocumentIntelligenceOptions> options,
        ILogger<AzureReceiptAnalyzer> logger)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(exceptions);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _client = client;
        _mapper = mapper;
        _exceptions = exceptions;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ReceiptAnalysisResult> AnalyzeAsync(
        ReceiptAnalysisRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var document = await BinaryData
            .FromStreamAsync(request.Content, cancellationToken)
            .ConfigureAwait(false);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));

        var analyzeOptions = new AnalyzeDocumentOptions(_options.ModelId, document);

        Operation<AnalyzeResult> operation;

        try
        {
            operation = await _client
                .AnalyzeDocumentAsync(WaitUntil.Completed, analyzeOptions, deadline.Token)
                .ConfigureAwait(false);
        }
        catch (RequestFailedException exception)
        {
            return Refused(request, exception);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return TimedOut(request);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Unexpected(request, exception);
        }

        var extraction = _mapper.Map(operation.Value);

        var operationId = operation.Id;

        _logger.LogDebug(
            "Receipt {ReceiptId} was read by Azure as operation {OperationId}.",
            request.ReceiptId.Value,
            operationId);

        return ReceiptAnalysisResult.Succeeded(extraction, operationId);
    }

    private ReceiptAnalysisResult Refused(
        ReceiptAnalysisRequest request,
        RequestFailedException exception)
    {
        var outcome = _exceptions.Map(exception);
        var detail = Describe(exception);

        _logger.LogWarning(
            "Azure refused receipt {ReceiptId}: HTTP {Status}, code {ErrorCode}, read as {Outcome}.",
            request.ReceiptId.Value,
            exception.Status,
            exception.ErrorCode ?? "none",
            outcome);

        return Failure(outcome, exception.ErrorCode, detail);
    }

    private ReceiptAnalysisResult TimedOut(ReceiptAnalysisRequest request)
    {
        _logger.LogWarning(
            "Azure did not answer for receipt {ReceiptId} within {TimeoutSeconds}s. The page is "
            + "counted as spent, because the call may have been carried out.",
            request.ReceiptId.Value,
            _options.TimeoutSeconds);

        return ReceiptAnalysisResult.ProviderError(
            TimeoutErrorCode,
            $"No answer within {_options.TimeoutSeconds}s.");
    }

    private ReceiptAnalysisResult Unexpected(ReceiptAnalysisRequest request, Exception exception)
    {
        _logger.LogWarning(
            exception,
            "Analysing receipt {ReceiptId} failed for a reason the provider did not name.",
            request.ReceiptId.Value);

        return ReceiptAnalysisResult.ProviderError(
            exception.GetType().Name,
            Truncate(exception.Message));
    }

    private static ReceiptAnalysisResult Failure(
        ReceiptAnalysisOutcome outcome,
        string? errorCode,
        string? errorDetail) =>
        outcome switch
        {
            ReceiptAnalysisOutcome.QuotaExhausted =>
                ReceiptAnalysisResult.QuotaExhausted(errorCode, errorDetail),
            ReceiptAnalysisOutcome.Throttled =>
                ReceiptAnalysisResult.Throttled(errorCode, errorDetail),
            ReceiptAnalysisOutcome.Unreadable =>
                ReceiptAnalysisResult.Unreadable(errorCode, errorDetail),

            _ => ReceiptAnalysisResult.ProviderError(errorCode, errorDetail),
        };

    private static string Describe(RequestFailedException exception)
    {
        var message = exception.Message;
        var end = message.IndexOfAny(['\r', '\n']);
        var sentence = end < 0 ? message : message[..end];

        return Truncate($"HTTP {exception.Status}. {sentence.Trim()}");
    }

    private static string Truncate(string detail) =>
        detail.Length <= MaxErrorDetailLength
            ? detail
            : detail[..MaxErrorDetailLength];
}
