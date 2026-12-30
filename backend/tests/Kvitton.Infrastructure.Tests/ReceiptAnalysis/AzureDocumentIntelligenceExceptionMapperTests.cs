using System.Net;
using Azure;
using Azure.Core.Pipeline;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class AzureDocumentIntelligenceExceptionMapperTests
{
    private const string Endpoint = "https://receipt-analyzer.example.com/";

    private const string Key = "not-a-real-key"; // gitleaks:allow

    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0x03];

    private static readonly AzureDocumentIntelligenceExceptionMapper Mapper = new();

    [Fact]
    public async Task The_tier_saying_it_is_spent_is_quota_exhaustion()
    {
        var exception = await RefusalFromAzureAsync(new StubAnalyzeTransport
        {
            AnalyzeStatus = HttpStatusCode.Forbidden,
        });

        Assert.Equal(403, exception.Status);
        Assert.Equal("403", exception.ErrorCode);
        Assert.Equal(ReceiptAnalysisOutcome.QuotaExhausted, Mapper.Map(exception));
    }

    [Fact]
    public async Task A_403_that_says_nothing_about_a_quota_is_a_provider_error()
    {
        var exception = await RefusalFromAzureAsync(new StubAnalyzeTransport
        {
            AnalyzeStatus = HttpStatusCode.Forbidden,
            AnalyzeErrorBody = StubAnalyzeTransport.Error(
                "403",
                "Access denied due to Virtual Network/Firewall rules."),
        });

        Assert.Equal(403, exception.Status);
        Assert.Equal(ReceiptAnalysisOutcome.ProviderError, Mapper.Map(exception));
    }

    [Fact]
    public async Task A_document_the_service_could_not_read_is_unreadable_despite_the_200()
    {
        var exception = await RefusalFromAzureAsync(new StubAnalyzeTransport
        {
            OperationPayload = StubAnalyzeTransport.Failed(),
        });

        Assert.Equal(200, exception.Status);
        Assert.Equal("InvalidContent", exception.ErrorCode);
        Assert.Equal(ReceiptAnalysisOutcome.Unreadable, Mapper.Map(exception));
    }

    [Theory]
    [InlineData("InvalidContent")]
    [InlineData("InvalidImage")]
    [InlineData("InvalidContentDimensions")]
    [InlineData("InvalidContentLength")]
    [InlineData("UnsupportedContent")]
    [InlineData("UnsupportedMediaType")]
    public void A_document_the_service_refused_to_read_is_unreadable(string code)
    {
        Assert.Equal(
            ReceiptAnalysisOutcome.Unreadable,
            Mapper.Map(Refusal(200, code, "The file is corrupted or format is unsupported.")));
    }

    [Fact]
    public void A_content_code_outranks_the_status_it_arrived_with()
    {
        Assert.Equal(
            ReceiptAnalysisOutcome.Unreadable,
            Mapper.Map(Refusal(400, "InvalidContent", "The file is corrupted.")));
    }

    [Theory]
    [InlineData(429, "429")]
    [InlineData(429, "TooManyRequests")]
    [InlineData(429, null)]
    [InlineData(200, "429")]
    [InlineData(400, "TooManyRequests")]
    public void A_request_that_arrived_too_quickly_is_throttling(int status, string? code)
    {
        Assert.Equal(
            ReceiptAnalysisOutcome.Throttled,
            Mapper.Map(Refusal(status, code, "Rate limit is exceeded. Try again in 1 seconds.")));
    }

    [Fact]
    public void A_rate_limit_is_not_read_as_a_spent_tier_because_it_used_the_word()
    {
        Assert.Equal(
            ReceiptAnalysisOutcome.Throttled,
            Mapper.Map(Refusal(
                429,
                "429",
                "Requests to the Analyze operation have exceeded the quota for your tier.")));
    }

    [Theory]
    [InlineData("Out of call volume quota for FormRecognizer F0 pricing tier. Please retry after 1 day.")]
    [InlineData("out of call volume for this resource")]
    [InlineData("Monthly QUOTA exceeded.")]
    public void A_403_that_names_the_quota_is_exhaustion(string message)
    {
        Assert.Equal(
            ReceiptAnalysisOutcome.QuotaExhausted,
            Mapper.Map(Refusal(403, "403", message)));
    }

    [Theory]
    [InlineData(401, "Unauthorized")]
    [InlineData(500, "InternalServerError")]
    public void The_quota_sentence_alone_does_not_stop_the_month(int status, string code)
    {
        Assert.Equal(
            ReceiptAnalysisOutcome.ProviderError,
            Mapper.Map(Refusal(status, code, "Out of call volume quota.")));
    }

    [Theory]
    [InlineData(401, "Unauthorized")]
    [InlineData(403, "AccessDenied")]
    [InlineData(404, "ModelNotFound")]
    [InlineData(400, "InvalidRequest")]
    [InlineData(400, "InvalidArgument")]
    [InlineData(409, "Conflict")]
    [InlineData(500, "InternalServerError")]
    [InlineData(503, "ServiceUnavailable")]
    [InlineData(200, "InternalServerError")]
    public void Anything_else_is_a_provider_error(int status, string code)
    {
        Assert.Equal(
            ReceiptAnalysisOutcome.ProviderError,
            Mapper.Map(Refusal(status, code, "Something went wrong.")));
    }

    [Theory]
    [InlineData("invalidcontent")]
    [InlineData("INVALIDCONTENT")]
    public void A_code_is_recognised_whatever_case_it_arrives_in(string code)
    {
        Assert.Equal(
            ReceiptAnalysisOutcome.Unreadable,
            Mapper.Map(Refusal(200, code, "The file is corrupted.")));
    }

    [Fact]
    public void Nothing_it_is_given_comes_back_out()
    {
        Assert.Equal(ReceiptAnalysisOutcome.ProviderError, Mapper.Map(null!));
        Assert.Equal(ReceiptAnalysisOutcome.ProviderError, Mapper.Map(Refusal(0, null, string.Empty)));
        Assert.Equal(
            ReceiptAnalysisOutcome.ProviderError,
            Mapper.Map(Refusal(0, string.Empty, "The remote name could not be resolved.")));
    }

    [Fact]
    public void No_refusal_is_ever_read_as_a_success()
    {
        var refusals = new[]
        {
            Refusal(200, "InvalidContent", "The file is corrupted."),
            Refusal(400, "InvalidRequest", "Invalid request."),
            Refusal(403, "403", "Out of call volume quota for FormRecognizer F0 pricing tier."),
            Refusal(429, "429", "Rate limit is exceeded."),
            Refusal(500, "InternalServerError", "An unexpected error occurred."),
        };

        Assert.All(
            refusals,
            refusal => Assert.NotEqual(ReceiptAnalysisOutcome.Succeeded, Mapper.Map(refusal)));
    }

    private static RequestFailedException Refusal(int status, string? code, string message) =>
        new(status, message, code, innerException: null);

    private static async Task<RequestFailedException> RefusalFromAzureAsync(
        StubAnalyzeTransport transport)
    {
        var options = new AzureDocumentIntelligenceOptions
        {
            Endpoint = Endpoint,
            ApiKey = Key,
            TimeoutSeconds = 60,
        };

        var clientOptions = AzureDocumentIntelligenceClientFactory.CreateClientOptions();
        clientOptions.Transport = new HttpClientTransport(new HttpClient(transport));

        var exceptions = new ScriptedExceptionMapper(ReceiptAnalysisOutcome.ProviderError);

        var analyzer = new AzureReceiptAnalyzer(
            AzureDocumentIntelligenceClientFactory.Create(options, clientOptions),
            new RecordingReceiptMapper(),
            exceptions,
            Options.Create(options),
            NullLogger<AzureReceiptAnalyzer>.Instance);

        await using var image = new MemoryStream(Image);

        await analyzer.AnalyzeAsync(new ReceiptAnalysisRequest(ReceiptId.New(), image, "image/jpeg"));

        Assert.NotNull(exceptions.LastException);

        return exceptions.LastException;
    }
}
