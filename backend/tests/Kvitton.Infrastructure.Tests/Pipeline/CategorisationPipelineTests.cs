using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.Fake;
using Kvitton.Infrastructure.Tests.Database;

namespace Kvitton.Infrastructure.Tests.Pipeline;

[Collection(SqlServerCollection.Name)]
public class CategorisationPipelineTests
{
    private static readonly DateOnly ADay = new(2045, 6, 10);

    private const int IcaMaxi = 0;
    private const int CircleK = 1;
    private const int Elgiganten = 4;
    private const int Pressbyran = 5;

    private readonly SqlServerDatabase _database;

    public CategorisationPipelineTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Each_seeded_merchant_rule_files_its_receipt_and_an_unruled_shop_falls_through()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var ica = await ProcessAsync(world, user, IcaMaxi).ConfigureAwait(true);
        var circleK = await ProcessAsync(world, user, CircleK).ConfigureAwait(true);
        var elgiganten = await ProcessAsync(world, user, Elgiganten).ConfigureAwait(true);
        var pressbyran = await ProcessAsync(world, user, Pressbyran).ConfigureAwait(true);

        Assert.Equal(await world.CategoryIdForKeyAsync("livsmedel").ConfigureAwait(true), ica.CategoryId);
        Assert.Equal(await world.CategoryIdForKeyAsync("drivmedel").ConfigureAwait(true), circleK.CategoryId);
        Assert.Equal(await world.CategoryIdForKeyAsync("elektronik").ConfigureAwait(true), elgiganten.CategoryId);
        Assert.Equal(await world.CategoryIdForKeyAsync("ovrigt").ConfigureAwait(true), pressbyran.CategoryId);

        Assert.Equal(1, (await world.SystemRuleAsync("circle k").ConfigureAwait(true)).TimesApplied);
        Assert.Equal(0, (await world.SystemRuleAsync("willys").ConfigureAwait(true)).TimesApplied);
    }

    [RequiresSqlServerFact]
    public async Task A_system_rule_s_decision_is_cached_on_the_merchant_for_the_next_receipt()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var first = await ProcessAsync(world, user, IcaMaxi).ConfigureAwait(true);

        var livsmedel = await world.CategoryIdForKeyAsync("livsmedel").ConfigureAwait(true);
        var merchant = await world.MerchantAsync(first.MerchantId!.Value).ConfigureAwait(true);

        Assert.Equal(livsmedel, merchant.DefaultCategoryId);

        world.Clock.Advance(TimeSpan.FromDays(4));

        var second = await ProcessAsync(world, user, IcaMaxi, ADay.AddDays(-4)).ConfigureAwait(true);

        Assert.Equal(livsmedel, second.CategoryId);
        Assert.Equal(first.MerchantId, second.MerchantId);
    }

    [RequiresSqlServerFact]
    public async Task A_correction_on_the_first_receipt_categorises_the_second_from_the_same_shop()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var livsmedel = await world.CategoryIdForKeyAsync("livsmedel").ConfigureAwait(true);
        var ovrigt = await world.CategoryIdForKeyAsync("ovrigt").ConfigureAwait(true);

        var first = await ProcessAsync(world, user, Pressbyran).ConfigureAwait(true);

        Assert.Equal(ovrigt, first.CategoryId);

        var correction = await world.CorrectCategoryAsync(first.Id, user, livsmedel).ConfigureAwait(true);

        Assert.True(correction.IsSuccess);
        Assert.True(correction.Value.RuleLearned);

        var learned = Assert.Single(await world.LearnedRulesAsync(user).ConfigureAwait(true));
        Assert.Equal(livsmedel, learned.CategoryId);

        world.Clock.Advance(TimeSpan.FromHours(1));

        var second = await ProcessAsync(world, user, Pressbyran).ConfigureAwait(true);

        Assert.Equal(livsmedel, second.CategoryId);

        Assert.Single(await world.LearnedRulesAsync(user).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_learned_rule_outranks_the_seeded_rule_and_the_merchant_default()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var livsmedel = await world.CategoryIdForKeyAsync("livsmedel").ConfigureAwait(true);
        var elektronik = await world.CategoryIdForKeyAsync("elektronik").ConfigureAwait(true);

        var first = await ProcessAsync(world, user, IcaMaxi).ConfigureAwait(true);

        Assert.Equal(livsmedel, first.CategoryId);

        var correction = await world.CorrectCategoryAsync(first.Id, user, elektronik).ConfigureAwait(true);

        Assert.True(correction.Value.RuleLearned);

        world.Clock.Advance(TimeSpan.FromDays(6));

        var second = await ProcessAsync(world, user, IcaMaxi, ADay.AddDays(-6)).ConfigureAwait(true);

        Assert.Equal(elektronik, second.CategoryId);

        var merchant = await world.MerchantAsync(second.MerchantId!.Value).ConfigureAwait(true);
        Assert.Equal(livsmedel, merchant.DefaultCategoryId);
    }

    [RequiresSqlServerFact]
    public async Task A_geocoded_merchant_is_never_asked_about_again()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var first = await ProcessAsync(world, user, IcaMaxi).ConfigureAwait(true);

        var pending = await world.PendingGeocodingAsync().ConfigureAwait(true);
        Assert.Equal(first.MerchantId!.Value, Assert.Single(pending).Id);

        var pass = await world.GeocodeAsync().ConfigureAwait(true);

        Assert.Equal(1, pass.Succeeded);
        Assert.Single(world.Geocoder.Requests);

        var placed = await world.MerchantAsync(first.MerchantId!.Value).ConfigureAwait(true);
        Assert.Equal(MerchantGeocodeStatus.Success, placed.GeocodeStatus);
        Assert.Equal(59.3326m, placed.Latitude);

        world.Clock.Advance(TimeSpan.FromDays(5));

        var second = await ProcessAsync(world, user, IcaMaxi, ADay.AddDays(-5)).ConfigureAwait(true);

        Assert.Equal(first.MerchantId, second.MerchantId);
        Assert.Empty(await world.PendingGeocodingAsync().ConfigureAwait(true));

        var secondPass = await world.GeocodeAsync().ConfigureAwait(true);

        Assert.Equal(0, secondPass.Count);
        Assert.Single(world.Geocoder.Requests);

        var stillPlaced = await world.MerchantAsync(first.MerchantId!.Value).ConfigureAwait(true);
        Assert.Equal(59.3326m, stillPlaced.Latitude);
        Assert.Equal(placed.GeocodedAtUtc, stillPlaced.GeocodedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task A_captured_device_coordinate_survives_processing_and_is_cleared_on_request()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var located = await world
            .UploadAsync(user, deviceLocation: (59.302400m, 18.051500m))
            .ConfigureAwait(true);
        world.Analyzer.Answer(located, ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(IcaMaxi, ADay)));
        await world.ProcessAsync(located, user).ConfigureAwait(true);

        await world.GeocodeAsync().ConfigureAwait(true);

        var afterPipeline = await world.LoadAsync(located, user).ConfigureAwait(true);

        Assert.Equal(ReceiptLocationSource.DeviceGps, afterPipeline.LocationSource);
        Assert.Equal(59.302400m, afterPipeline.Latitude);
        Assert.Equal(18.051500m, afterPipeline.Longitude);

        var cleared = await world.ClearLocationsAsync(user).ConfigureAwait(true);

        Assert.Equal(1, cleared.Count);

        var afterClear = await world.LoadAsync(located, user).ConfigureAwait(true);

        Assert.Null(afterClear.LocationSource);
        Assert.Null(afterClear.Latitude);
        Assert.Null(afterClear.Longitude);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_uploaded_without_a_coordinate_never_gains_one()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var bare = await ProcessAsync(world, user, IcaMaxi).ConfigureAwait(true);

        await world.GeocodeAsync().ConfigureAwait(true);

        var afterPipeline = await world.LoadAsync(bare.Id, user).ConfigureAwait(true);

        Assert.Null(afterPipeline.LocationSource);
        Assert.Null(afterPipeline.Latitude);
        Assert.Null(afterPipeline.LocationCapturedAtUtc);

        Assert.Equal(0, (await world.ClearLocationsAsync(user).ConfigureAwait(true)).Count);
    }

    private Task<PipelineWorld> NewWorldAsync() =>
        PipelineWorld.CreateAsync(_database, monthlyPageLimit: 100, defaultUserMonthlyPages: 100);

    private static async Task<Receipt> ProcessAsync(
        PipelineWorld world,
        Guid user,
        int sample,
        DateOnly? on = null)
    {
        var id = await world.UploadAsync(user).ConfigureAwait(true);

        world.Analyzer.Answer(
            id,
            ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(sample, on ?? ADay)));

        await world.ProcessAsync(id, user).ConfigureAwait(true);

        return await world.LoadAsync(id, user).ConfigureAwait(true);
    }
}
