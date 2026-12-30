using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;
using Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class DocumentAISmokeTests
{
    [RequiresDocumentAISmokeFact]
    [Trait("Category", "DocumentAISmoke")]
    public async Task A_committed_swedish_receipt_completes_without_azure_configuration()
    {
        var baseUrl = Environment.GetEnvironmentVariable("KVITTON_DOCUMENTAI_BASE_URL")
            ?? "http://127.0.0.1:8000";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ReceiptAnalysis:Provider"] = "DocumentAI",
                ["DocumentAI:BaseUrl"] = baseUrl,
                ["DocumentAI:TimeoutSeconds"] = "120",
                ["DocumentAI:Username"] = Environment.GetEnvironmentVariable("KVITTON_DOCUMENTAI_USERNAME"),
                ["DocumentAI:Password"] = Environment.GetEnvironmentVariable("KVITTON_DOCUMENTAI_PASSWORD"),
            })
            .Build();

        using var services = new ServiceCollection()
            .AddLogging()
            .AddKvittonReceiptAnalysis(configuration)
            .BuildServiceProvider();

        var analyzer = services.GetRequiredService<IReceiptAnalyzer>();
        var azure = services.GetRequiredService<IOptions<AzureDocumentIntelligenceOptions>>().Value;

        Assert.IsType<DocumentAIReceiptAnalyzer>(analyzer);
        Assert.True(string.IsNullOrEmpty(azure.Endpoint));
        Assert.True(string.IsNullOrEmpty(azure.ApiKey));

        var syntheticFixture = Environment.GetEnvironmentVariable("KVITTON_DOCUMENTAI_SYNTHETIC_FIXTURE");
        var fixture = syntheticFixture ?? Path.Combine(
            AppContext.BaseDirectory,
            "Imaging",
            "Fixtures",
            "sample-01.jpg");
        await using var image = File.OpenRead(fixture);

        var result = await analyzer.AnalyzeAsync(
            new ReceiptAnalysisRequest(ReceiptId.New(), image,
                Path.GetExtension(fixture).Equals(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg",
                ReceiptReanalysis.CurrentRevision),
            CancellationToken.None);

        Assert.Equal(ReceiptAnalysisOutcome.Succeeded, result.Outcome);
        Assert.True(result.Extraction!.AnalysisRevision >= ReceiptReanalysis.CurrentRevision);
        if (syntheticFixture is not null)
        {
            var expected = decimal.Parse(
                Environment.GetEnvironmentVariable("KVITTON_DOCUMENTAI_EXPECTED_SEK") ?? "60",
                System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(Money.From(expected, "SEK"), result.Extraction!.Total!.Value);
            Assert.False(string.IsNullOrWhiteSpace(result.ProviderOperationId));
            return;
        }
        Assert.Equal("Testboden AB", result.Extraction!.Merchant!.Value.Value);
        Assert.Equal(new DateOnly(2025, 3, 1), result.Extraction.TransactionDate!.Value);
        Assert.Equal(Money.From(60m, "SEK"), result.Extraction.Total!.Value);
        Assert.NotEmpty(result.Extraction.Items);
        Assert.False(string.IsNullOrWhiteSpace(result.ProviderOperationId));
    }
}
