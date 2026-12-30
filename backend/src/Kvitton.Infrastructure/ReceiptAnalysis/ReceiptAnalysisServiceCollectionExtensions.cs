using Kvitton.Application.Admin;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Application.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;
using Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;
using Kvitton.Infrastructure.ReceiptAnalysis.Fake;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.ReceiptAnalysis;

public static class ReceiptAnalysisServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonReceiptAnalysis(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddSingleton(provider => new ReceiptReanalysisAvailability(
            provider.GetRequiredService<IOptions<ReceiptAnalysisOptions>>().Value.Provider
                == ReceiptAnalysisProvider.DocumentAI));

        services
            .AddOptions<AzureDocumentIntelligenceOptions>()
            .Bind(configuration.GetSection(AzureDocumentIntelligenceOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                options => IsAbsoluteHttpsOrAbsent(options.Endpoint),
                AzureDocumentIntelligenceOptions.SectionName
                    + ":Endpoint must be an absolute https URI, for example "
                    + "https://receipt-analyzer.example.com/.")
            .ValidateOnStart();

        services
            .AddOptions<DocumentAIOptions>()
            .Bind(configuration.GetSection(DocumentAIOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                options => IsValidDocumentAIBaseUrl(options.BaseUrl),
                DocumentAIOptions.SectionName
                    + ":BaseUrl must be an absolute http or https origin without credentials, "
                    + "query string, or fragment.")
            .Validate(
                options => (string.IsNullOrEmpty(options.Username)
                        && string.IsNullOrEmpty(options.Password))
                    || (!string.IsNullOrEmpty(options.Username)
                        && !options.Username.Contains(':')
                        && !string.IsNullOrEmpty(options.Password)
                        && Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var authUri)
                        && authUri.Scheme == Uri.UriSchemeHttps),
                "DocumentAI credentials require HTTPS and both Username and Password.")
            .ValidateOnStart();

        services
            .AddOptions<ReceiptAnalysisOptions>()
            .Bind(configuration.GetSection(ReceiptAnalysisOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate<IOptions<AzureDocumentIntelligenceOptions>>(
                (options, azure) => !SelectsAzure(options)
                    || !string.IsNullOrWhiteSpace(azure.Value.Endpoint),
                AzureDocumentIntelligenceOptions.SectionName
                    + ":Endpoint is required when "
                    + ReceiptAnalysisOptions.SectionName
                    + ":Provider is '"
                    + nameof(ReceiptAnalysisProvider.AzureDocumentIntelligence)
                    + "'. It is the address of the F0 resource, and its region is where every "
                    + "uploaded receipt is processed and held for 24 hours (spec §11.1).")
            .Validate<IOptions<AzureDocumentIntelligenceOptions>>(
                (options, azure) => !SelectsAzure(options)
                    || !string.IsNullOrWhiteSpace(azure.Value.ApiKey),
                AzureDocumentIntelligenceOptions.SectionName
                    + ":ApiKey is required when "
                    + ReceiptAnalysisOptions.SectionName
                    + ":Provider is '"
                    + nameof(ReceiptAnalysisProvider.AzureDocumentIntelligence)
                    + "'. It is a secret: supply it with 'dotnet user-secrets' in development and "
                    + "as the AzureDocumentIntelligence__ApiKey environment variable on a server, "
                    + "never in a committed file.")
            .ValidateOnStart();

        services.AddSingleton<IReceiptAnalyzer>(CreateAnalyzer);
        services.AddHttpClient(
            DocumentAIReceiptAnalyzer.HttpClientName,
            (services, client) =>
            {
                var options = services.GetRequiredService<IOptions<DocumentAIOptions>>().Value;
                client.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute);
                client.Timeout = Timeout.InfiniteTimeSpan;
            });

        services.AddScoped<IAdminHealthReadModel, SqlAdminHealthReadModel>();

        return services;
    }

    private static IReceiptAnalyzer CreateAnalyzer(IServiceProvider services)
    {
        var provider = services
            .GetRequiredService<IOptions<ReceiptAnalysisOptions>>()
            .Value
            .Provider;

        return provider switch
        {
            ReceiptAnalysisProvider.Fake => new FakeReceiptAnalyzer(),
            ReceiptAnalysisProvider.DocumentAI => CreateDocumentAIAnalyzer(services),
            ReceiptAnalysisProvider.AzureDocumentIntelligence => CreateAzureAnalyzer(services),
            _ => throw new InvalidOperationException(
                $"{ReceiptAnalysisOptions.SectionName}:Provider is '{provider}', which no analyzer "
                + "implements. Reading receipts with the fake instead would be worse than not "
                + "reading them: the deployment would look healthy while filing invented sample "
                + "data against real receipts."),
        };
    }

    private static AzureReceiptAnalyzer CreateAzureAnalyzer(IServiceProvider services)
    {
        var options = services.GetRequiredService<IOptions<AzureDocumentIntelligenceOptions>>();

        return new AzureReceiptAnalyzer(
            AzureDocumentIntelligenceClientFactory.Create(options.Value),
            new AzureReceiptMapper(),
            new AzureDocumentIntelligenceExceptionMapper(),
            options,
            services.GetRequiredService<ILogger<AzureReceiptAnalyzer>>());
    }

    private static DocumentAIReceiptAnalyzer CreateDocumentAIAnalyzer(IServiceProvider services) =>
        new(
            services.GetRequiredService<IHttpClientFactory>(),
            new DocumentAIReceiptMapper(),
            services.GetRequiredService<IOptions<DocumentAIOptions>>());

    private static bool SelectsAzure(ReceiptAnalysisOptions options) =>
        options.Provider is ReceiptAnalysisProvider.AzureDocumentIntelligence;

    private static bool IsAbsoluteHttpsOrAbsent(string? endpoint) =>
        string.IsNullOrWhiteSpace(endpoint)
        || (Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps);

    private static bool IsValidDocumentAIBaseUrl(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        return string.IsNullOrEmpty(uri.UserInfo)
            && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment);
    }
}
