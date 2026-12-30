using Kvitton.Infrastructure.ReceiptAnalysis;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;
using Microsoft.Extensions.Configuration;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

internal static class AzureSmokeSettings
{
    internal const string TraitName = "Category";

    internal const string TraitValue = "AzureSmoke";

    internal const string EnabledVariable = "KVITTON_AZURE_SMOKE";

    internal const int PagesPerRun = 1;

    internal const string EndpointVariable = "AzureDocumentIntelligence__Endpoint";

    internal const string ApiKeyVariable = "AzureDocumentIntelligence__ApiKey";

    private static readonly Lazy<string?> Refusal = new(Look, isThreadSafe: true);

    internal static string? DisabledReason => Refusal.Value;

    internal static bool IsEnabled => DisabledReason is null;

    internal static IConfiguration Credentials()
    {
        var found = new ConfigurationBuilder()
            .AddUserSecrets(typeof(AzureSmokeSettings).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build();

        var section = found.GetSection(AzureDocumentIntelligenceOptions.SectionName);
        var endpoint = section["Endpoint"];
        var apiKey = section["ApiKey"];

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new InvalidOperationException(Missing("Endpoint", EndpointVariable));
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(Missing("ApiKey", ApiKeyVariable));
        }

        return new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    [$"{ReceiptAnalysisOptions.SectionName}:Provider"] =
                        nameof(ReceiptAnalysisProvider.AzureDocumentIntelligence),
                    [$"{AzureDocumentIntelligenceOptions.SectionName}:Endpoint"] = endpoint,
                    [$"{AzureDocumentIntelligenceOptions.SectionName}:ApiKey"] = apiKey,
                })
            .Build();
    }

    private static string? Look()
    {
        var stated = System.Environment.GetEnvironmentVariable(EnabledVariable);

        if (string.IsNullOrWhiteSpace(stated))
        {
            return $"{EnabledVariable} is not set, so nothing here calls Azure. Set it to "
                + $"{PagesPerRun} to allow a smoke run, which spends {PagesPerRun} of the month's "
                + "500 free pages and does not get it back. See docs/development.md, "
                + "\"The smoke test\".";
        }

        if (!int.TryParse(stated, out var pages))
        {
            return $"{EnabledVariable} is not a number of pages. Set it to {PagesPerRun}, which is "
                + "what a complete smoke run spends. See docs/development.md, \"The smoke test\".";
        }

        if (pages != PagesPerRun)
        {
            return $"{EnabledVariable} says {pages} page(s), but a complete smoke run spends "
                + $"{PagesPerRun}. State the real number. See docs/development.md, "
                + "\"The smoke test\".";
        }

        return null;
    }

    private static string Missing(string key, string variable) =>
        $"{AzureDocumentIntelligenceOptions.SectionName}:{key} is not configured, and "
        + $"{EnabledVariable} says this run may call Azure. Supply it with 'dotnet user-secrets "
        + $"set \"{AzureDocumentIntelligenceOptions.SectionName}:{key}\" ...' in "
        + $"backend/src/Kvitton.Api, or as the {variable} environment variable.";
}
