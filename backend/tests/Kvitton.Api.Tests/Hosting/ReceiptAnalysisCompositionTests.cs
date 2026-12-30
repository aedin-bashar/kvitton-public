using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Infrastructure.ReceiptAnalysis;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;
using Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;
using Kvitton.Infrastructure.ReceiptAnalysis.Fake;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Api.Tests.Hosting;

public class ReceiptAnalysisCompositionTests
{
    private const string Endpoint = "https://receipt-analyzer.example.com/";

    private const string Key = "not-a-real-key"; // gitleaks:allow

    [Fact]
    public async Task The_composed_api_reads_receipts_with_the_fake()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        using var scope = harness.Services.CreateScope();

        var analyzer = scope.ServiceProvider.GetRequiredService<IReceiptAnalyzer>();

        Assert.IsType<FakeReceiptAnalyzer>(analyzer);
    }

    [Fact]
    public async Task The_shipped_configuration_selects_the_fake_and_the_receipt_model()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        var analysis = harness.Services.GetRequiredService<IOptions<ReceiptAnalysisOptions>>().Value;
        var azure = harness.Services
            .GetRequiredService<IOptions<AzureDocumentIntelligenceOptions>>()
            .Value;
        var documentAI = harness.Services
            .GetRequiredService<IOptions<DocumentAIOptions>>()
            .Value;

        Assert.Equal(ReceiptAnalysisProvider.Fake, analysis.Provider);
        Assert.Equal("prebuilt-receipt", azure.ModelId);
        Assert.Equal(60, azure.TimeoutSeconds);
        Assert.Equal("http://127.0.0.1:8000", documentAI.BaseUrl);
        Assert.Equal(120, documentAI.TimeoutSeconds);

        Assert.True(string.IsNullOrEmpty(azure.Endpoint));
        Assert.True(string.IsNullOrEmpty(azure.ApiKey));
    }

    [Fact]
    public async Task Selecting_azure_without_an_endpoint_or_a_key_stops_the_host()
    {
        var failure = await Assert.ThrowsAsync<OptionsValidationException>(
            () => AuthApiHarness.StartAsync(
                ("ReceiptAnalysis:Provider", "AzureDocumentIntelligence")));

        Assert.Contains(
            "AzureDocumentIntelligence:Endpoint is required",
            failure.Message,
            StringComparison.Ordinal);

        Assert.Contains(
            "AzureDocumentIntelligence:ApiKey is required",
            failure.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Selecting_azure_composes_the_azure_analyzer()
    {
        await using var harness = await AuthApiHarness.StartAsync(
            ("ReceiptAnalysis:Provider", "AzureDocumentIntelligence"),
            ("AzureDocumentIntelligence:Endpoint", Endpoint),
            ("AzureDocumentIntelligence:ApiKey", Key));

        using var scope = harness.Services.CreateScope();

        var analyzer = scope.ServiceProvider.GetRequiredService<IReceiptAnalyzer>();

        Assert.IsType<AzureReceiptAnalyzer>(analyzer);
    }

    [Fact]
    public async Task Selecting_documentai_composes_it_without_any_azure_setting()
    {
        await using var harness = await AuthApiHarness.StartAsync(
            ("ReceiptAnalysis:Provider", "DocumentAI"),
            ("DocumentAI:BaseUrl", "http://127.0.0.1:8000"),
            ("AzureDocumentIntelligence:Endpoint", string.Empty));

        using var scope = harness.Services.CreateScope();

        var analyzer = scope.ServiceProvider.GetRequiredService<IReceiptAnalyzer>();
        var azure = scope.ServiceProvider
            .GetRequiredService<IOptions<AzureDocumentIntelligenceOptions>>()
            .Value;

        Assert.IsType<DocumentAIReceiptAnalyzer>(analyzer);
        Assert.True(string.IsNullOrEmpty(azure.Endpoint));
        Assert.True(string.IsNullOrEmpty(azure.ApiKey));
    }
}
