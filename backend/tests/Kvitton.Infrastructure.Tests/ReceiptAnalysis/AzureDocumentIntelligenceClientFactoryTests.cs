using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class AzureDocumentIntelligenceClientFactoryTests
{
    private const string Endpoint = "https://receipt-analyzer.example.com/";

    private const string Key = "not-a-real-key"; // gitleaks:allow

    [Fact]
    public void Nothing_about_a_receipt_is_logged_by_the_sdk()
    {
        Assert.False(
            AzureDocumentIntelligenceClientFactory.CreateClientOptions()
                .Diagnostics
                .IsLoggingContentEnabled);
    }

    [Fact]
    public void Each_client_gets_its_own_options()
    {
        Assert.NotSame(
            AzureDocumentIntelligenceClientFactory.CreateClientOptions(),
            AzureDocumentIntelligenceClientFactory.CreateClientOptions());
    }

    [Fact]
    public void A_configured_resource_gets_a_client()
    {
        Assert.NotNull(AzureDocumentIntelligenceClientFactory.Create(Configured()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void There_is_no_client_without_a_resource_to_point_at(string? endpoint)
    {
        var options = Configured();
        options.Endpoint = endpoint;

        var refusal = Assert.Throws<InvalidOperationException>(
            () => AzureDocumentIntelligenceClientFactory.Create(options));

        Assert.Contains("Endpoint", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void There_is_no_client_without_a_key_and_the_refusal_does_not_quote_one()
    {
        var options = Configured();
        options.ApiKey = null;

        var refusal = Assert.Throws<InvalidOperationException>(
            () => AzureDocumentIntelligenceClientFactory.Create(options));

        Assert.Contains("ApiKey", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Key, refusal.Message, StringComparison.Ordinal);
    }

    private static AzureDocumentIntelligenceOptions Configured() => new()
    {
        Endpoint = Endpoint,
        ApiKey = Key,
    };
}
