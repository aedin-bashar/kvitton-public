using Kvitton.Application.Admin;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.ReceiptAnalysis;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;
using Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;
using Kvitton.Infrastructure.ReceiptAnalysis.Fake;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class ReceiptAnalysisRegistrationTests
{
    private const string Endpoint = "https://receipt-analyzer.example.com/";

    private const string Key = "not-a-real-key"; // gitleaks:allow

    [Fact]
    public void The_fake_is_what_reads_receipts()
    {
        using var services = Build();

        Assert.Equal(ReceiptAnalysisProvider.Fake, Analysis(services).Provider);
        Assert.IsType<FakeReceiptAnalyzer>(services.GetRequiredService<IReceiptAnalyzer>());
    }

    [Fact]
    public void Selecting_azure_is_what_composes_the_azure_analyzer()
    {
        using var services = Build(Azure());

        Assert.Equal(
            ReceiptAnalysisProvider.AzureDocumentIntelligence,
            Analysis(services).Provider);

        Assert.IsType<AzureReceiptAnalyzer>(services.GetRequiredService<IReceiptAnalyzer>());
    }

    [Fact]
    public void Selecting_documentai_needs_no_azure_configuration()
    {
        using var services = Build(new Dictionary<string, string?>
        {
            ["ReceiptAnalysis:Provider"] = "DocumentAI",
            ["DocumentAI:BaseUrl"] = "http://127.0.0.1:8000",
        });

        Assert.Equal(ReceiptAnalysisProvider.DocumentAI, Analysis(services).Provider);
        Assert.IsType<DocumentAIReceiptAnalyzer>(services.GetRequiredService<IReceiptAnalyzer>());
        Assert.Null(Azure(services).Endpoint);
        Assert.Null(Azure(services).ApiKey);
    }

    [Fact]
    public void The_documentai_section_has_safe_local_defaults()
    {
        var options = DocumentAI(Build());

        Assert.Equal("http://127.0.0.1:8000", options.BaseUrl);
        Assert.Equal(120, options.TimeoutSeconds);
    }

    [Theory]
    [InlineData("http://documentai.test/documentai/", "test", "test-password")]
    [InlineData("https://documentai.test/documentai/", "test", null)]
    [InlineData("https://documentai.test/documentai/", null, "test-password")]
    [InlineData("https://documentai.test/documentai/", "invalid:user", "test-password")]
    public void Documentai_credentials_require_https_and_a_complete_pair(
        string baseUrl, string? username, string? password)
    {
        using var services = Build(new Dictionary<string, string?>
        {
            ["DocumentAI:BaseUrl"] = baseUrl,
            ["DocumentAI:Username"] = username,
            ["DocumentAI:Password"] = password,
        });
        var error = Assert.Throws<OptionsValidationException>(() => DocumentAI(services));
        Assert.DoesNotContain("test-password", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("documentai:8000")]
    [InlineData("ftp://127.0.0.1/")]
    [InlineData("http://user:password@127.0.0.1/")]
    [InlineData("http://127.0.0.1/?secret=value")]
    [InlineData("http://127.0.0.1/#fragment")]
    public void An_invalid_documentai_origin_stops_options_validation(string baseUrl)
    {
        using var services = Build(new Dictionary<string, string?>
        {
            ["DocumentAI:BaseUrl"] = baseUrl,
        });

        Assert.Throws<OptionsValidationException>(() => DocumentAI(services));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_analyzer_serves_every_scope(bool azure)
    {
        using var services = Build(azure ? Azure() : null);
        using var scope = services.CreateScope();
        using var other = services.CreateScope();

        Assert.Same(
            scope.ServiceProvider.GetRequiredService<IReceiptAnalyzer>(),
            other.ServiceProvider.GetRequiredService<IReceiptAnalyzer>());
    }

    [Fact]
    public void The_azure_section_defaults_to_the_specifications_model_and_timeout()
    {
        var options = Azure(Build());

        Assert.Equal("prebuilt-receipt", options.ModelId);
        Assert.Equal(60, options.TimeoutSeconds);
        Assert.Null(options.Endpoint);
        Assert.Null(options.ApiKey);
    }

    [Fact]
    public void The_azure_section_is_read_from_configuration()
    {
        var options = Azure(Build(new Dictionary<string, string?>
        {
            ["AzureDocumentIntelligence:Endpoint"] = Endpoint,
            ["AzureDocumentIntelligence:ApiKey"] = Key,
            ["AzureDocumentIntelligence:ModelId"] = "prebuilt-receipt.2026-01-01",
            ["AzureDocumentIntelligence:TimeoutSeconds"] = "90",
        }));

        Assert.Equal(Endpoint, options.Endpoint);
        Assert.Equal(Key, options.ApiKey);
        Assert.Equal("prebuilt-receipt.2026-01-01", options.ModelId);
        Assert.Equal(90, options.TimeoutSeconds);
    }

    [Theory]
    [InlineData("AzureDocumentIntelligence:Endpoint")]
    [InlineData("AzureDocumentIntelligence:ApiKey")]
    public void Selecting_azure_requires_an_endpoint_and_a_key(string missing)
    {
        var settings = Azure();

        settings.Remove(missing);

        var failure = Assert.Throws<OptionsValidationException>(() => Analysis(Build(settings)));

        Assert.Contains(missing, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Both_missing_settings_are_reported_together()
    {
        var settings = Azure();

        settings.Remove("AzureDocumentIntelligence:Endpoint");
        settings.Remove("AzureDocumentIntelligence:ApiKey");

        var failure = Assert.Throws<OptionsValidationException>(() => Analysis(Build(settings)));

        Assert.Contains("Endpoint is required", failure.Message, StringComparison.Ordinal);
        Assert.Contains("ApiKey is required", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void No_failure_message_repeats_the_key()
    {
        var settings = Azure();

        settings.Remove("AzureDocumentIntelligence:Endpoint");

        var failure = Assert.Throws<OptionsValidationException>(() => Analysis(Build(settings)));

        Assert.DoesNotContain(Key, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_azure_settings_are_ignored_while_the_fake_is_selected()
    {
        var settings = Azure();

        settings["ReceiptAnalysis:Provider"] = "Fake";
        settings.Remove("AzureDocumentIntelligence:Endpoint");
        settings.Remove("AzureDocumentIntelligence:ApiKey");

        using var services = Build(settings);

        Assert.Equal(ReceiptAnalysisProvider.Fake, Analysis(services).Provider);
        Assert.IsType<FakeReceiptAnalyzer>(services.GetRequiredService<IReceiptAnalyzer>());
    }

    [Theory]
    [InlineData("http://receipt-analyzer.example.com/")]
    [InlineData("receipt-analyzer.example.com")]
    [InlineData("/documentintelligence")]
    public void An_endpoint_that_is_not_an_absolute_https_uri_is_refused(string endpoint)
    {
        var settings = new Dictionary<string, string?>
        {
            ["AzureDocumentIntelligence:Endpoint"] = endpoint,
        };

        var failure = Assert.Throws<OptionsValidationException>(() => Azure(Build(settings)));

        Assert.Contains("absolute https URI", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_model_id_is_refused()
    {
        var settings = new Dictionary<string, string?>
        {
            ["AzureDocumentIntelligence:ModelId"] = "",
        };

        Assert.Throws<OptionsValidationException>(() => Azure(Build(settings)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("4")]
    [InlineData("301")]
    [InlineData("900")]
    public void A_timeout_outside_the_recovery_workers_margin_is_refused(string seconds)
    {
        var settings = new Dictionary<string, string?>
        {
            ["AzureDocumentIntelligence:TimeoutSeconds"] = seconds,
        };

        Assert.Throws<OptionsValidationException>(() => Azure(Build(settings)));
    }

    [Fact]
    public void A_provider_that_is_not_one_of_the_two_stops_the_host()
    {
        var settings = new Dictionary<string, string?>
        {
            ["ReceiptAnalysis:Provider"] = "AzureFormRecognizer",
        };

        Assert.Throws<InvalidOperationException>(() => Analysis(Build(settings)));
    }

    [Theory]
    [InlineData("7")]
    [InlineData("-1")]
    public void A_provider_that_is_a_number_the_enum_does_not_know_stops_the_host(string provider)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ReceiptAnalysis:Provider"] = provider,
        };

        Assert.Throws<OptionsValidationException>(() => Analysis(Build(settings)));
    }

    [Fact]
    public void The_admin_health_read_model_resolves_scoped_over_the_request_context()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:Kvitton"] = "Server=.;Database=Kvitton;Trusted_Connection=True;",
            })
            .Build();

        using var services = new ServiceCollection()
            .AddLogging()
            .AddKvittonPersistence(configuration)
            .AddKvittonReceiptAnalysis(configuration)
            .BuildServiceProvider();

        using var scope = services.CreateScope();

        var readModel = scope.ServiceProvider.GetRequiredService<IAdminHealthReadModel>();

        Assert.IsType<SqlAdminHealthReadModel>(readModel);
        Assert.Same(readModel, scope.ServiceProvider.GetRequiredService<IAdminHealthReadModel>());

        using var other = scope.ServiceProvider.CreateScope();

        Assert.NotSame(readModel, other.ServiceProvider.GetRequiredService<IAdminHealthReadModel>());
    }

    private static Dictionary<string, string?> Azure() =>
        new(StringComparer.Ordinal)
        {
            ["ReceiptAnalysis:Provider"] = "AzureDocumentIntelligence",
            ["AzureDocumentIntelligence:Endpoint"] = Endpoint,
            ["AzureDocumentIntelligence:ApiKey"] = Key,
        };

    private static ServiceProvider Build(Dictionary<string, string?>? settings = null) =>
        new ServiceCollection()
            .AddLogging()
            .AddKvittonReceiptAnalysis(
                new ConfigurationBuilder()
                    .AddInMemoryCollection(settings ?? [])
                    .Build())
            .BuildServiceProvider();

    private static ReceiptAnalysisOptions Analysis(ServiceProvider services) =>
        services.GetRequiredService<IOptions<ReceiptAnalysisOptions>>().Value;

    private static AzureDocumentIntelligenceOptions Azure(ServiceProvider services) =>
        services.GetRequiredService<IOptions<AzureDocumentIntelligenceOptions>>().Value;

    private static DocumentAIOptions DocumentAI(ServiceProvider services) =>
        services.GetRequiredService<IOptions<DocumentAIOptions>>().Value;
}
