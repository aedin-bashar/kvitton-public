using System.Globalization;
using System.Reflection;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;
using Kvitton.Infrastructure.Tests.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class AzureSmokeTests
{
    private const string GroceryReceipt = "sample-02.jpg";

    private const string ExpectedMerchantFragment = "DEMO";

    private static readonly DateOnly ExpectedDate = new(2025, 3, 2);
    private static readonly Money ExpectedTotal = Money.From(53.41m, "SEK");
    private static readonly Money ExpectedVatAmount = Money.From(3.03m, "SEK");

    private const decimal ExpectedVatRate = 6.00m;

    private readonly ITestOutputHelper _output;

    public AzureSmokeTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [RequiresAzureSmokeFact]
    [Trait(AzureSmokeSettings.TraitName, AzureSmokeSettings.TraitValue)]
    public async Task A_synthetic_swedish_receipt_is_read_by_the_real_service()
    {
        _output.WriteLine(
            $"This run spends {AzureSmokeSettings.PagesPerRun} of the month's 500 free pages "
            + $"(spec §10.1), on {GroceryReceipt}.");

        await using var services = new ServiceCollection()
            .AddLogging()
            .AddKvittonReceiptAnalysis(AzureSmokeSettings.Credentials())
            .BuildServiceProvider();

        var analyzer = services.GetRequiredService<IReceiptAnalyzer>();

        Assert.IsType<AzureReceiptAnalyzer>(analyzer);

        await using var image = new MemoryStream(TestImages.Photograph(GroceryReceipt));

        var result = await analyzer.AnalyzeAsync(
            new ReceiptAnalysisRequest(ReceiptId.New(), image, "image/jpeg"));

        Assert.True(
            result.IsSuccess,
            $"The page was spent and the reading did not arrive: {result.Outcome}, "
            + $"code '{result.ErrorCode ?? "none"}', {result.ErrorDetail ?? "no detail"}.");

        Assert.False(
            string.IsNullOrWhiteSpace(result.ProviderOperationId),
            "The reading arrived without an operation id, so the copy Azure holds for 24 hours "
            + "cannot be deleted early (spec §20).");

        var receipt = result.Extraction;
        Assert.NotNull(receipt);

        Report(receipt, result.ProviderOperationId!);

        var merchant = receipt.Merchant?.Value.Value;
        Assert.NotNull(merchant);
        Assert.Contains(ExpectedMerchantFragment, merchant, StringComparison.OrdinalIgnoreCase);

        Assert.NotNull(receipt.TransactionDate);
        Assert.Equal(ExpectedDate, receipt.TransactionDate.Value);

        Assert.NotNull(receipt.Total);
        Assert.Equal(ExpectedTotal, receipt.Total.Value);

        var vat = Assert.Single(receipt.TaxDetails);
        Assert.Equal(ExpectedVatRate, vat.Rate);
        Assert.Equal(ExpectedVatAmount, vat.Amount);

        Assert.NotEmpty(receipt.Items);
    }

    [Fact]
    public void Every_test_that_may_call_azure_is_behind_the_opt_in()
    {
        Assert.All(
            AzureSmokeTestMethods(),
            method => Assert.True(
                method.GetCustomAttribute<RequiresAzureSmokeFactAttribute>() is not null,
                $"{Name(method)} carries the {AzureSmokeSettings.TraitValue} trait but is not a "
                + $"[{nameof(RequiresAzureSmokeFactAttribute)}], so an ordinary 'dotnet test' would "
                + "run it and spend a page."));
    }

    [Fact]
    public void Every_test_behind_the_opt_in_carries_the_trait_the_pipelines_exclude()
    {
        var guarded = TestMethods()
            .Where(method => method.GetCustomAttribute<RequiresAzureSmokeFactAttribute>() is not null);

        Assert.All(
            guarded,
            method => Assert.True(
                CarriesSmokeTrait(method),
                $"{Name(method)} is a [{nameof(RequiresAzureSmokeFactAttribute)}] without "
                + $"[Trait(\"{AzureSmokeSettings.TraitName}\", \"{AzureSmokeSettings.TraitValue}\")], "
                + "so both pipelines would run it."));
    }

    [Fact]
    public void A_complete_smoke_run_spends_the_number_of_pages_the_opt_in_states()
    {
        var pages = AzureSmokeTestMethods().Count;

        Assert.Equal(AzureSmokeSettings.PagesPerRun, pages);
    }

    private void Report(ExtractedReceipt receipt, string operationId)
    {
        _output.WriteLine($"operation   {operationId}");
        _output.WriteLine($"merchant    {receipt.Merchant?.Value.Value ?? "(none)"}");
        _output.WriteLine($"date        {Text(receipt.TransactionDate?.Value)}");
        _output.WriteLine($"total       {Text(receipt.Total?.Value)}");
        _output.WriteLine($"VAT         {receipt.TaxDetails.Count} rate(s): "
            + string.Join(", ", receipt.TaxDetails.Select(detail =>
                $"{Text(detail.Rate)} % = {detail.Amount}")));
        _output.WriteLine($"line items  {receipt.Items.Count}");
    }

    private static string Text(object? value) =>
        value switch
        {
            null => "(none)",
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "(none)",
        };

    private static IReadOnlyList<MethodInfo> AzureSmokeTestMethods() =>
        [.. TestMethods().Where(CarriesSmokeTrait)];

    private static IEnumerable<MethodInfo> TestMethods() =>
        typeof(AzureSmokeTests).Assembly
            .GetTypes()
            .SelectMany(type => type.GetMethods(
                BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static
                | BindingFlags.DeclaredOnly))
            .Where(method => method.GetCustomAttributes<FactAttribute>(inherit: true).Any());

    private static bool CarriesSmokeTrait(MethodInfo method) =>
        IsSmokeTrait(method.GetCustomAttributesData())
        || IsSmokeTrait(method.DeclaringType?.GetCustomAttributesData() ?? []);

    private static bool IsSmokeTrait(IEnumerable<CustomAttributeData> attributes) =>
        attributes.Any(attribute =>
            attribute.AttributeType == typeof(TraitAttribute)
            && attribute.ConstructorArguments.Count == 2
            && (string?)attribute.ConstructorArguments[0].Value == AzureSmokeSettings.TraitName
            && (string?)attribute.ConstructorArguments[1].Value == AzureSmokeSettings.TraitValue);

    private static string Name(MethodInfo method) =>
        $"{method.DeclaringType?.Name}.{method.Name}";
}
