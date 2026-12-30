using Azure;
using Azure.AI.DocumentIntelligence;

namespace Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;

internal static class AzureDocumentIntelligenceClientFactory
{
    public static DocumentIntelligenceClient Create(AzureDocumentIntelligenceOptions options) =>
        Create(options, CreateClientOptions());

    public static DocumentIntelligenceClient Create(
        AzureDocumentIntelligenceOptions options,
        DocumentIntelligenceClientOptions clientOptions)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clientOptions);

        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            throw new InvalidOperationException(
                $"{AzureDocumentIntelligenceOptions.SectionName}:Endpoint is not configured.");
        }

        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new InvalidOperationException(
                $"{AzureDocumentIntelligenceOptions.SectionName}:ApiKey is not configured.");
        }

        return new DocumentIntelligenceClient(
            new Uri(options.Endpoint),
            new AzureKeyCredential(options.ApiKey),
            clientOptions);
    }

    public static DocumentIntelligenceClientOptions CreateClientOptions()
    {
        var clientOptions = new DocumentIntelligenceClientOptions(
            DocumentIntelligenceClientOptions.ServiceVersion.V2024_11_30);

        clientOptions.Diagnostics.IsLoggingContentEnabled = false;

        return clientOptions;
    }
}
