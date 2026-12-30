using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Kvitton.Application.ReceiptAnalysis;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;

public sealed class DocumentAIReceiptAnalyzer : IReceiptAnalyzer
{
    internal const string HttpClientName = "DocumentAI";
    internal const string AnalyzePath = "api/documents/analyze?receipt_only=true";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IDocumentAIReceiptMapper _mapper;
    private readonly DocumentAIOptions _options;

    internal DocumentAIReceiptAnalyzer(
        IHttpClientFactory httpClientFactory,
        IDocumentAIReceiptMapper mapper,
        IOptions<DocumentAIOptions> options)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(options);

        _httpClientFactory = httpClientFactory;
        _mapper = mapper;
        _options = options.Value;
    }

    public async Task<ReceiptAnalysisResult> AnalyzeAsync(
        ReceiptAnalysisRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));

        using var content = new MultipartFormDataContent();
        using var borrowedStream = new NonDisposingReadStream(request.Content);
        using var file = new StreamContent(borrowedStream);
        file.Headers.ContentType = MediaTypeHeaderValue.Parse(request.ContentType);
        content.Add(file, "file", FileName(request));

        try
        {
            if (request.MinimumAnalysisRevision > 0
                && !await SupportsRevisionAsync(request.MinimumAnalysisRevision, timeout.Token, cancellationToken)
                    .ConfigureAwait(false))
            {
                return ReceiptAnalysisResult.Throttled("documentai.revision_unavailable",
                    "DocumentAI is not ready for the requested extraction revision.");
            }

            using var message = new HttpRequestMessage(HttpMethod.Post,
                new Uri(new Uri(_options.BaseUrl.TrimEnd('/') + "/"), AnalyzePath));
            message.Content = content;
            if (!string.IsNullOrEmpty(_options.Username))
            {
                message.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(
                        $"{_options.Username}:{_options.Password}")));
            }

            using var response = await _httpClientFactory
                .CreateClient(HttpClientName)
                .SendAsync(message, timeout.Token)
                .ConfigureAwait(false);

            var operationId = OperationId(response);

            if (!response.IsSuccessStatusCode)
            {
                return Failure(response.StatusCode, operationId);
            }

            var document = await JsonSerializer
                .DeserializeAsync<DocumentAIResponse>(
                    await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false),
                    cancellationToken: timeout.Token)
                .ConfigureAwait(false);

            if (document is null)
            {
                return ReceiptAnalysisResult.ProviderError(
                    "documentai.empty_response",
                    "DocumentAI returned an empty success response.",
                    operationId);
            }

            if (!string.Equals(document.DocumentType, "receipt", StringComparison.Ordinal))
            {
                return ReceiptAnalysisResult.Unreadable(
                    "documentai.not_receipt",
                    "DocumentAI did not classify the document as a receipt.",
                    operationId);
            }

            return ReceiptAnalysisResult.Succeeded(_mapper.Map(document), operationId);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ReceiptAnalysisResult.ProviderError(
                "documentai.timeout",
                "DocumentAI did not answer before the configured timeout.");
        }
        catch (HttpRequestException)
        {
            return ReceiptAnalysisResult.ProviderError(
                "documentai.unavailable",
                "DocumentAI could not be reached.");
        }
        catch (JsonException)
        {
            return ReceiptAnalysisResult.ProviderError(
                "documentai.invalid_response",
                "DocumentAI returned an invalid success response.");
        }
    }

    internal Task<bool> SupportsRevisionAsync(int revision, CancellationToken cancellationToken) =>
        SupportsRevisionAsync(revision, cancellationToken, cancellationToken);

    private async Task<bool> SupportsRevisionAsync(int minimumRevision,
        CancellationToken timeoutToken, CancellationToken callerToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(timeoutToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Get,
                new Uri(new Uri(_options.BaseUrl.TrimEnd('/') + "/"), "api/documents/capabilities"));
            if (!string.IsNullOrEmpty(_options.Username))
            {
                message.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                    Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.Username}:{_options.Password}")));
            }
            using var response = await _httpClientFactory.CreateClient(HttpClientName)
                .SendAsync(message, deadline.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            var metadata = await JsonSerializer.DeserializeAsync<DocumentAIMetadata>(
                await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false),
                cancellationToken: deadline.Token).ConfigureAwait(false);
            return metadata?.AnalysisRevision >= minimumRevision;
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested) { return false; }
        catch (HttpRequestException) { return false; }
        catch (JsonException) { return false; }
    }

    private static ReceiptAnalysisResult Failure(HttpStatusCode status, string? operationId) =>
        status switch
        {
            HttpStatusCode.RequestEntityTooLarge
                or HttpStatusCode.UnsupportedMediaType
                or HttpStatusCode.UnprocessableEntity => ReceiptAnalysisResult.Unreadable(
                    $"documentai.http_{(int)status}",
                    "DocumentAI rejected the receipt bytes.",
                    operationId),
            HttpStatusCode.TooManyRequests => ReceiptAnalysisResult.Throttled(
                "documentai.http_429",
                "DocumentAI asked Kvitton to retry later.",
                operationId),
            _ => ReceiptAnalysisResult.ProviderError(
                $"documentai.http_{(int)status}",
                "DocumentAI returned a service error.",
                operationId),
        };

    private static string? OperationId(HttpResponseMessage response) =>
        response.Headers.TryGetValues("X-Request-ID", out var values)
            ? values.FirstOrDefault()
            : null;

    private static string FileName(ReceiptAnalysisRequest request) =>
        $"{request.ReceiptId}{(request.ContentType == "image/png" ? ".png" : ".jpg")}";
}
