using System.Net;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class DocumentAIReceiptAnalyzerTests
{
    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF, 0xE0, 0x01];

    [Theory]
    [InlineData("https://documentai.test/documentai")]
    [InlineData("https://documentai.test/documentai/")]
    public async Task Https_prefix_and_credentials_are_sent_in_the_request(string baseUrl)
    {
        var handler = new RecordingHandler(request =>
        {
            Assert.Equal("Basic", request.Headers.Authorization!.Scheme);
            Assert.Equal("dGVzdDp0ZXN0LXBhc3N3b3Jk", request.Headers.Authorization.Parameter);
            return Response(HttpStatusCode.OK, Success);
        });
        var analyzer = Analyzer(handler, baseUrl, "test", "test-password");
        Assert.Equal(ReceiptAnalysisOutcome.Succeeded, (await AnalyzeAsync(analyzer)).Outcome);
        Assert.Equal("https://documentai.test/documentai/api/documents/analyze?receipt_only=true", handler.Uri!.ToString());
    }

    [Fact]
    public async Task A_successful_response_posts_the_multipart_receipt_and_maps_it()
    {
        var handler = new RecordingHandler(_ => Response(HttpStatusCode.OK, Success));
        var analyzer = Analyzer(handler);
        var stream = new MemoryStream(Image);

        var result = await analyzer.AnalyzeAsync(
            new ReceiptAnalysisRequest(ReceiptId.New(), stream, "image/jpeg"),
            CancellationToken.None);

        Assert.Equal(ReceiptAnalysisOutcome.Succeeded, result.Outcome);
        Assert.Equal("request-123", result.ProviderOperationId);
        Assert.Equal("Testbutik", result.Extraction!.Merchant!.Value.Value);
        Assert.Equal(new TimeOnly(10, 7, 46), result.Extraction.TransactionTime!.Value);
        Assert.Equal(Money.From(125m, "SEK"), result.Extraction.Total!.Value);
        Assert.Equal("http://documentai.test/api/documents/analyze?receipt_only=true", handler.Uri!.ToString());
        Assert.Equal("multipart/form-data", handler.MediaType);
        Assert.Contains("name=file", handler.Body, StringComparison.Ordinal);
        Assert.Contains("Content-Type: image/jpeg", handler.Body, StringComparison.Ordinal);
        Assert.True(stream.CanRead);
        Assert.Equal(Image.Length, stream.Position);
    }

    public static TheoryData<HttpStatusCode, ReceiptAnalysisOutcome, string> HttpFailures =>
        new()
        {
            { HttpStatusCode.RequestEntityTooLarge, ReceiptAnalysisOutcome.Unreadable, "documentai.http_413" },
            { HttpStatusCode.UnsupportedMediaType, ReceiptAnalysisOutcome.Unreadable, "documentai.http_415" },
            { HttpStatusCode.UnprocessableEntity, ReceiptAnalysisOutcome.Unreadable, "documentai.http_422" },
            { HttpStatusCode.TooManyRequests, ReceiptAnalysisOutcome.Throttled, "documentai.http_429" },
            { HttpStatusCode.InternalServerError, ReceiptAnalysisOutcome.ProviderError, "documentai.http_500" },
            { HttpStatusCode.ServiceUnavailable, ReceiptAnalysisOutcome.ProviderError, "documentai.http_503" },
        };

    [Theory]
    [MemberData(nameof(HttpFailures))]
    public async Task Http_failures_become_safe_kvitton_outcomes(
        HttpStatusCode status,
        ReceiptAnalysisOutcome expected,
        string expectedCode)
    {
        const string sensitiveBody = "card 4111111111111111 and raw receipt text";
        var analyzer = Analyzer(new RecordingHandler(_ => Response(status, sensitiveBody)));

        var result = await AnalyzeAsync(analyzer);

        Assert.Equal(expected, result.Outcome);
        Assert.Equal(expectedCode, result.ErrorCode);
        Assert.Equal("request-123", result.ProviderOperationId);
        Assert.DoesNotContain(sensitiveBody, result.ErrorDetail, StringComparison.Ordinal);
        Assert.DoesNotContain("4111111111111111", result.ErrorDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_network_failure_is_a_provider_error_without_the_exception_message()
    {
        const string sensitiveMessage = "DNS failed for secret.internal";
        var analyzer = Analyzer(
            new RecordingHandler(_ => throw new HttpRequestException(sensitiveMessage)));

        var result = await AnalyzeAsync(analyzer);

        Assert.Equal(ReceiptAnalysisOutcome.ProviderError, result.Outcome);
        Assert.Equal("documentai.unavailable", result.ErrorCode);
        Assert.DoesNotContain(sensitiveMessage, result.ErrorDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_provider_timeout_is_a_provider_error()
    {
        var analyzer = Analyzer(
            new RecordingHandler(_ => throw new OperationCanceledException("provider timed out")));

        var result = await AnalyzeAsync(analyzer);

        Assert.Equal(ReceiptAnalysisOutcome.ProviderError, result.Outcome);
        Assert.Equal("documentai.timeout", result.ErrorCode);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    public async Task A_malformed_or_empty_success_body_is_a_provider_error(string body)
    {
        var analyzer = Analyzer(new RecordingHandler(_ => Response(HttpStatusCode.OK, body)));

        var result = await AnalyzeAsync(analyzer);

        Assert.Equal(ReceiptAnalysisOutcome.ProviderError, result.Outcome);
        Assert.StartsWith("documentai.", result.ErrorCode, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("invoice")]
    [InlineData("unknown")]
    [InlineData(null)]
    public async Task A_success_body_that_is_not_a_receipt_is_unreadable(string? documentType)
    {
        var body = $$"""
            {
              "document_type": {{(documentType is null ? "null" : $"\"{documentType}\"")}},
              "supplier": {},
              "items": [],
              "raw_text": ""
            }
            """;
        var analyzer = Analyzer(new RecordingHandler(_ => Response(HttpStatusCode.OK, body)));

        var result = await AnalyzeAsync(analyzer);

        Assert.Equal(ReceiptAnalysisOutcome.Unreadable, result.Outcome);
        Assert.Equal("documentai.not_receipt", result.ErrorCode);
    }

    [Fact]
    public async Task Caller_cancellation_propagates_instead_of_failing_the_receipt()
    {
        var analyzer = Analyzer(new RecordingHandler(_ => Response(HttpStatusCode.OK, Success)));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => AnalyzeAsync(analyzer, cancellation.Token));
    }

    private static Task<ReceiptAnalysisResult> AnalyzeAsync(
        DocumentAIReceiptAnalyzer analyzer,
        CancellationToken cancellationToken = default) =>
        analyzer.AnalyzeAsync(
            new ReceiptAnalysisRequest(
                ReceiptId.New(),
                new MemoryStream(Image),
                "image/jpeg"),
            cancellationToken);

    [Theory]
    [InlineData(404, "{}")]
    [InlineData(503, "{}")]
    [InlineData(200, "{}")]
    [InlineData(200, "{invalid")]
    [InlineData(200, "{\"analysis_revision\":1}")]
    [InlineData(200, "{\"analysis_revision\":2}")]
    [InlineData(200, "{\"analysis_revision\":3}")]
    [InlineData(200, "{\"analysis_revision\":4}")]
    [InlineData(200, "{\"analysis_revision\":5}")]
    [InlineData(200, "{\"analysis_revision\":6}")]
    public async Task Older_or_unavailable_service_waits_without_submitting_ocr(int status, string body)
    {
        var calls = 0;
        var handler = new RecordingHandler(message =>
        {
            calls++;
            Assert.Equal(HttpMethod.Get, message.Method);
            Assert.EndsWith("/api/documents/capabilities", message.RequestUri!.ToString());
            Assert.Equal("Basic", message.Headers.Authorization!.Scheme);
            return Response((HttpStatusCode)status, body);
        });
        using var stream = new MemoryStream(Image);
        var result = await Analyzer(handler, "https://documentai.test/documentai/", "test", "test-password")
            .AnalyzeAsync(new ReceiptAnalysisRequest(ReceiptId.New(), stream, "image/jpeg", ReceiptReanalysis.CurrentRevision));
        Assert.Equal(ReceiptAnalysisOutcome.Throttled, result.Outcome);
        Assert.Equal("documentai.revision_unavailable", result.ErrorCode);
        Assert.Equal(0, stream.Position);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Ready_service_is_checked_before_the_single_ocr_submission()
    {
        var methods = new List<HttpMethod>();
        var handler = new RecordingHandler(message =>
        {
            methods.Add(message.Method);
            return message.Method == HttpMethod.Get
                ? Response(HttpStatusCode.OK, "{\"analysis_revision\":10}")
                : Response(HttpStatusCode.OK, Success);
        });
        using var stream = new MemoryStream(Image);
        var result = await Analyzer(handler).AnalyzeAsync(
            new ReceiptAnalysisRequest(ReceiptId.New(), stream, "image/jpeg", ReceiptReanalysis.CurrentRevision));
        Assert.Equal(ReceiptAnalysisOutcome.Succeeded, result.Outcome);
        Assert.Equal(new[] { HttpMethod.Get, HttpMethod.Post }, methods);
    }

    [Fact]
    public async Task Readiness_network_failure_waits_without_reading_the_image()
    {
        using var stream = new MemoryStream(Image);
        var analyzer = Analyzer(new RecordingHandler(_ => throw new HttpRequestException("private detail")));
        var result = await analyzer.AnalyzeAsync(new ReceiptAnalysisRequest(ReceiptId.New(), stream, "image/jpeg", ReceiptReanalysis.CurrentRevision));
        Assert.Equal(ReceiptAnalysisOutcome.Throttled, result.Outcome);
        Assert.Equal(0, stream.Position);
        Assert.DoesNotContain("private detail", result.ErrorDetail);
    }

    private static DocumentAIReceiptAnalyzer Analyzer(HttpMessageHandler handler,
        string baseUrl = "http://documentai.test/", string? username = null, string? password = null)
    {
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri(baseUrl),
            Timeout = Timeout.InfiniteTimeSpan,
        };

        return new DocumentAIReceiptAnalyzer(
            new StaticHttpClientFactory(client),
            new DocumentAIReceiptMapper(),
            Options.Create(new DocumentAIOptions
            {
                BaseUrl = client.BaseAddress.ToString(),
                TimeoutSeconds = 30,
                Username = username,
                Password = password,
            }));
    }

    private static HttpResponseMessage Response(HttpStatusCode status, string json)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(json),
        };
        response.Headers.Add("X-Request-ID", "request-123");
        return response;
    }

    private const string Success = """
        {
          "source": { "filename": "receipt.jpg", "page_count": 1 },
          "document_type": "receipt",
          "supplier": {
            "name": "Testbutik",
            "organization_number": null,
            "vat_number": null,
            "address": null
          },
          "customer": { "name": null, "organization_number": null, "address": null },
          "document_number": null,
          "date": "2026-09-27",
          "time": "10:07:46",
          "due_date": null,
          "payment": { "ocr_number": null, "bankgiro": null, "plusgiro": null, "iban": null },
          "currency": "SEK",
          "subtotal": 100.0,
          "tax": 25.0,
          "total": 125.0,
          "items": [],
          "raw_text": "not retained",
          "warnings": [],
          "metadata": { "ocr_provider": "tesseract", "parser_version": "0.1" }
        }
        """;

    private sealed class StaticHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> answer)
        : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }

        public string? MediaType { get; private set; }

        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            MediaType = request.Content?.Headers.ContentType?.MediaType;
            Body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return answer(request);
        }
    }
}
