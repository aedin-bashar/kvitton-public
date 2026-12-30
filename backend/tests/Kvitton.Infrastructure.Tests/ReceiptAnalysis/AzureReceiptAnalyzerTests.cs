using System.Net;
using Azure;
using Azure.Core.Pipeline;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class AzureReceiptAnalyzerTests
{
    private const string Endpoint = "https://receipt-analyzer.example.com/";

    private const string Key = "not-a-real-key"; // gitleaks:allow

    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0x03];

    [Fact]
    public async Task The_image_is_posted_to_the_configured_resource()
    {
        var transport = new StubAnalyzeTransport();

        await AnalyseAsync(transport);

        var analyze = transport.Requests[0];

        Assert.Equal("POST", analyze.Method);
        Assert.Equal(
            "https://receipt-analyzer.example.com"
            + "/documentintelligence/documentModels/prebuilt-receipt:analyze",
            analyze.Uri.GetLeftPart(UriPartial.Path));
        Assert.Contains("api-version=2024-11-30", analyze.Uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_request_carries_the_key()
    {
        var transport = new StubAnalyzeTransport();

        await AnalyseAsync(transport);

        Assert.Equal(2, transport.Requests.Count);
        Assert.All(
            transport.Requests,
            request => Assert.Equal(Key, request.Headers["Ocp-Apim-Subscription-Key"]));
    }

    [Fact]
    public async Task The_bytes_that_arrive_are_the_bytes_that_were_stored()
    {
        var transport = new StubAnalyzeTransport();

        await AnalyseAsync(transport);

        Assert.Equal(
            $$"""{"base64Source":"{{Convert.ToBase64String(Image)}}"}""",
            transport.Requests[0].Body);
    }

    [Fact]
    public async Task The_image_stream_is_read_and_left_open()
    {
        var content = new MemoryStream(Image);

        await AnalyseAsync(new StubAnalyzeTransport(), content: content);

        Assert.True(content.CanRead);
        Assert.Equal(Image.Length, content.Position);
    }

    [Fact]
    public async Task A_reading_is_whatever_the_mapper_makes_of_it()
    {
        var mapper = new RecordingReceiptMapper();
        var exceptions = new ScriptedExceptionMapper(ReceiptAnalysisOutcome.ProviderError);

        var result = await AnalyseAsync(new StubAnalyzeTransport(), mapper, exceptions);

        Assert.Equal(ReceiptAnalysisOutcome.Succeeded, result.Outcome);
        Assert.Same(mapper.Extraction, result.Extraction);
        Assert.Equal(1, mapper.Calls);
        Assert.Equal("prebuilt-receipt", mapper.LastResult!.ModelId);
        Assert.Equal(0, exceptions.Calls);
    }

    [Fact]
    public async Task The_operation_id_is_the_one_azure_gave_the_analysis()
    {
        var result = await AnalyseAsync(new StubAnalyzeTransport());

        Assert.Equal(StubAnalyzeTransport.ResultId, result.ProviderOperationId);
    }

    [Theory]
    [InlineData(ReceiptAnalysisOutcome.QuotaExhausted)]
    [InlineData(ReceiptAnalysisOutcome.Throttled)]
    [InlineData(ReceiptAnalysisOutcome.Unreadable)]
    [InlineData(ReceiptAnalysisOutcome.ProviderError)]
    public async Task A_refusal_is_the_outcome_the_exception_mapper_gives_it(
        ReceiptAnalysisOutcome outcome)
    {
        var transport = new StubAnalyzeTransport { AnalyzeStatus = HttpStatusCode.Forbidden };
        var mapper = new RecordingReceiptMapper();
        var exceptions = new ScriptedExceptionMapper(outcome);

        var result = await AnalyseAsync(transport, mapper, exceptions);

        Assert.Equal(outcome, result.Outcome);
        Assert.Null(result.Extraction);
        Assert.Equal(0, mapper.Calls);
        Assert.Equal(1, exceptions.Calls);
        Assert.Equal(403, exceptions.LastException!.Status);
    }

    [Fact]
    public async Task The_tier_running_out_is_a_403_whose_code_is_403()
    {
        var transport = new StubAnalyzeTransport { AnalyzeStatus = HttpStatusCode.Forbidden };
        var exceptions = new ScriptedExceptionMapper(ReceiptAnalysisOutcome.QuotaExhausted);

        var result = await AnalyseAsync(transport, exceptions: exceptions);

        Assert.Equal("403", exceptions.LastException!.ErrorCode);
        Assert.Equal("403", result.ErrorCode);
        Assert.Contains(
            "Out of call volume quota",
            result.ErrorDetail!,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_analysis_the_service_gave_up_on_arrives_as_a_successful_http_call()
    {
        var transport = new StubAnalyzeTransport { OperationPayload = StubAnalyzeTransport.Failed() };
        var exceptions = new ScriptedExceptionMapper(ReceiptAnalysisOutcome.Unreadable);

        var result = await AnalyseAsync(transport, exceptions: exceptions);

        Assert.Equal(200, exceptions.LastException!.Status);
        Assert.Equal("InvalidContent", exceptions.LastException.ErrorCode);
        Assert.Equal(ReceiptAnalysisOutcome.Unreadable, result.Outcome);
    }

    [Fact]
    public async Task A_failure_is_described_in_one_line()
    {
        var transport = new StubAnalyzeTransport
        {
            AnalyzeStatus = HttpStatusCode.BadRequest,
            AnalyzeErrorBody = StubAnalyzeTransport.Error("InvalidRequest", "Invalid request."),
        };

        var result = await AnalyseAsync(transport);

        Assert.Equal("HTTP 400. Invalid request.", result.ErrorDetail);
    }

    [Fact]
    public async Task A_failure_described_at_length_is_cut_down()
    {
        var transport = new StubAnalyzeTransport
        {
            AnalyzeStatus = HttpStatusCode.BadRequest,
            AnalyzeErrorBody = StubAnalyzeTransport.Error("InvalidRequest", new string('x', 4000)),
        };

        var result = await AnalyseAsync(transport);

        Assert.True(
            result.ErrorDetail!.Length <= 400,
            $"An error detail of {result.ErrorDetail.Length} characters is not a summary.");
    }

    [Fact]
    public async Task A_cancelled_caller_is_told_so_rather_than_given_a_failure()
    {
        using var caller = new CancellationTokenSource();
        var transport = new StubAnalyzeTransport
        {
            BeforeResponse = async (_, token) =>
            {
                await caller.CancelAsync();
                await Task.Delay(Timeout.Infinite, token);
            },
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => AnalyseAsync(transport, cancellationToken: caller.Token));
    }

    [Fact]
    public async Task A_caller_who_has_already_given_up_is_not_sent_to_azure()
    {
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();

        var transport = new StubAnalyzeTransport();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => AnalyseAsync(transport, cancellationToken: caller.Token));

        Assert.Empty(transport.Requests);
    }

    [Fact]
    public async Task Kvitton_stops_waiting_on_its_own_deadline()
    {
        var transport = new StubAnalyzeTransport
        {
            BeforeResponse = (_, token) => Task.Delay(Timeout.Infinite, token),
        };

        var result = await AnalyseAsync(transport, timeoutSeconds: 5);

        Assert.Equal(ReceiptAnalysisOutcome.ProviderError, result.Outcome);
        Assert.Equal(AzureReceiptAnalyzer.TimeoutErrorCode, result.ErrorCode);
        Assert.Equal("No answer within 5s.", result.ErrorDetail);
    }

    [Fact]
    public async Task A_response_that_makes_no_sense_is_a_provider_error()
    {
        var transport = new StubAnalyzeTransport { OperationPayload = "not json at all" };
        var exceptions = new ScriptedExceptionMapper(ReceiptAnalysisOutcome.Unreadable);

        var result = await AnalyseAsync(transport, exceptions: exceptions);

        Assert.Equal(ReceiptAnalysisOutcome.ProviderError, result.Outcome);
        Assert.Equal(0, exceptions.Calls);
        Assert.NotNull(result.ErrorCode);
    }

    [Fact]
    public async Task There_is_nothing_to_analyse_without_a_request()
    {
        var analyzer = Build(new StubAnalyzeTransport());

        await Assert.ThrowsAsync<ArgumentNullException>(() => analyzer.AnalyzeAsync(null!));
    }

    private static async Task<ReceiptAnalysisResult> AnalyseAsync(
        StubAnalyzeTransport transport,
        RecordingReceiptMapper? mapper = null,
        ScriptedExceptionMapper? exceptions = null,
        Stream? content = null,
        int timeoutSeconds = 60,
        CancellationToken cancellationToken = default)
    {
        var analyzer = Build(transport, mapper, exceptions, timeoutSeconds);

        await using var image = content is null ? new MemoryStream(Image) : null;

        var request = new ReceiptAnalysisRequest(
            ReceiptId.New(),
            content ?? image!,
            "image/jpeg");

        return await analyzer.AnalyzeAsync(request, cancellationToken);
    }

    private static AzureReceiptAnalyzer Build(
        StubAnalyzeTransport transport,
        RecordingReceiptMapper? mapper = null,
        ScriptedExceptionMapper? exceptions = null,
        int timeoutSeconds = 60)
    {
        var options = new AzureDocumentIntelligenceOptions
        {
            Endpoint = Endpoint,
            ApiKey = Key,
            TimeoutSeconds = timeoutSeconds,
        };

        var clientOptions = AzureDocumentIntelligenceClientFactory.CreateClientOptions();
        clientOptions.Transport = new HttpClientTransport(new HttpClient(transport));

        return new AzureReceiptAnalyzer(
            AzureDocumentIntelligenceClientFactory.Create(options, clientOptions),
            mapper ?? new RecordingReceiptMapper(),
            exceptions ?? new ScriptedExceptionMapper(ReceiptAnalysisOutcome.ProviderError),
            Options.Create(options),
            NullLogger<AzureReceiptAnalyzer>.Instance);
    }
}
