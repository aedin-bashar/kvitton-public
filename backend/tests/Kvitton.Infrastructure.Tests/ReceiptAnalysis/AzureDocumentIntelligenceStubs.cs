using System.Net;
using System.Text;
using Azure;
using Azure.AI.DocumentIntelligence;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

internal sealed class StubAnalyzeTransport : HttpMessageHandler
{
    public const string ResultId = "8a5f2f1e-0d64-4f2b-9d33-2e0a3f7c11ab";

    private const string ApiVersion = "2024-11-30";

    public List<CapturedRequest> Requests { get; } = [];

    public HttpStatusCode AnalyzeStatus { get; set; } = HttpStatusCode.Accepted;

    public string AnalyzeErrorBody { get; set; } =
        Error("403", "Out of call volume quota for FormRecognizer F0 pricing tier.");

    public string OperationPayload { get; set; } = Succeeded();

    public Func<HttpRequestMessage, CancellationToken, Task>? BeforeResponse { get; set; }

    public static string Succeeded(string modelId = "prebuilt-receipt", string content = "ICA MAXI") =>
        $$"""
          {
            "status": "succeeded",
            "createdDateTime": "2026-08-16T10:00:00Z",
            "lastUpdatedDateTime": "2026-08-16T10:00:02Z",
            "analyzeResult": {
              "apiVersion": "{{ApiVersion}}",
              "modelId": "{{modelId}}",
              "stringIndexType": "utf16CodeUnit",
              "content": "{{content}}",
              "pages": [],
              "documents": []
            }
          }
          """;

    public static string Failed(
        string code = "InvalidContent",
        string message = "The file is corrupted or format is unsupported.") =>
        $$"""
          {
            "status": "failed",
            "createdDateTime": "2026-08-16T10:00:00Z",
            "lastUpdatedDateTime": "2026-08-16T10:00:02Z",
            "error": { "code": "{{code}}", "message": "{{message}}" }
          }
          """;

    public static string Error(string code, string message) =>
        $$$"""{"error":{"code":"{{{code}}}","message":"{{{message}}}"}}""";

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Requests.Add(await CapturedRequest.OfAsync(request, cancellationToken).ConfigureAwait(false));

        if (BeforeResponse is not null)
        {
            await BeforeResponse(request, cancellationToken).ConfigureAwait(false);
        }

        if (request.Method != HttpMethod.Post)
        {
            return Json(HttpStatusCode.OK, OperationPayload);
        }

        if (AnalyzeStatus != HttpStatusCode.Accepted)
        {
            return Json(AnalyzeStatus, AnalyzeErrorBody);
        }

        var accepted = Json(HttpStatusCode.Accepted, "{}");

        accepted.Headers.Add(
            "Operation-Location",
            $"{request.RequestUri!.GetLeftPart(UriPartial.Authority)}/documentintelligence"
            + $"/documentModels/prebuilt-receipt/analyzeResults/{ResultId}?api-version={ApiVersion}");

        accepted.Headers.Add("Retry-After", "0");

        return accepted;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status)
        {
            Content = new StreamContent(
                new Unbuffered(new MemoryStream(Encoding.UTF8.GetBytes(body))))
            {
                Headers = { ContentType = new("application/json") { CharSet = "utf-8" } },
            },
        };

    internal sealed record CapturedRequest(
        string Method,
        Uri Uri,
        string Body,
        IReadOnlyDictionary<string, string> Headers)
    {
        public static async Task<CapturedRequest> OfAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            return new CapturedRequest(
                request.Method.Method,
                request.RequestUri!,
                body,
                request.Headers.ToDictionary(
                    header => header.Key,
                    header => string.Join(",", header.Value),
                    StringComparer.OrdinalIgnoreCase));
        }
    }

    private sealed class Unbuffered(Stream inner) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) =>
            inner.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

internal sealed class RecordingReceiptMapper : IAzureReceiptMapper
{
    public ExtractedReceipt Extraction { get; } = new()
    {
        Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("ICA Maxi"), 0.98m),
    };

    public int Calls { get; private set; }

    public AnalyzeResult? LastResult { get; private set; }

    public ExtractedReceipt Map(AnalyzeResult result)
    {
        Calls++;
        LastResult = result;

        return Extraction;
    }
}

internal sealed class ScriptedExceptionMapper(ReceiptAnalysisOutcome outcome)
    : IAzureDocumentIntelligenceExceptionMapper
{
    public int Calls { get; private set; }

    public RequestFailedException? LastException { get; private set; }

    public ReceiptAnalysisOutcome Map(RequestFailedException exception)
    {
        Calls++;
        LastException = exception;

        return outcome;
    }
}
