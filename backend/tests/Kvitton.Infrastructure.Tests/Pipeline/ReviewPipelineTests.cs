using Kvitton.Application.Common;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.ReceiptAnalysis.Fake;
using Kvitton.Infrastructure.Tests.Database;

namespace Kvitton.Infrastructure.Tests.Pipeline;

[Collection(SqlServerCollection.Name)]
public class ReviewPipelineTests
{
    private static readonly DateOnly ADay = new(2026, 3, 10);

    private readonly SqlServerDatabase _database;

    public ReviewPipelineTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_corrected_field_and_an_untouched_one_both_survive_a_fresh_read()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var id = await world.UploadAsync(user).ConfigureAwait(true);

        world.Analyzer.Answer(id, ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(0, ADay)));

        await world.ProcessAsync(id, user).ConfigureAwait(true);

        var before = await world.LoadAsync(id, user).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.NeedsReview, before.Status);

        var correctedTotal = before.Total!.Value.Amount + 10m;

        var result = await world
            .CorrectAsync(id, user, WholeReceiptOf(before) with { Total = correctedTotal })
            .ConfigureAwait(true);

        Assert.True(result.IsSuccess);

        var after = await world.LoadAsync(id, user).ConfigureAwait(true);

        Assert.Equal(correctedTotal, after.Total!.Value.Amount);
        Assert.True(after.Total.WasUserCorrected);
        Assert.Equal(before.Total.Confidence, after.Total.Confidence);
        Assert.Equal(before.Total.OriginalText, after.Total.OriginalText);

        Assert.Equal(before.Merchant!.Value, after.Merchant!.Value);
        Assert.False(after.Merchant.WasUserCorrected);
        Assert.Equal(before.Merchant.Confidence, after.Merchant.Confidence);
    }

    [RequiresSqlServerFact]
    public async Task Adding_removing_and_reordering_items_leaves_exactly_the_expected_rows()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var id = await world.UploadAsync(user).ConfigureAwait(true);

        world.Analyzer.Answer(id, ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(0, ADay)));

        await world.ProcessAsync(id, user).ConfigureAwait(true);

        var before = await world.LoadAsync(id, user).ConfigureAwait(true);

        Assert.Equal(6, before.Items.Count);

        var kept = before.Items[2];
        var edited = before.Items[0];

        var corrections = WholeReceiptOf(before) with
        {
            Items =
            [
                new ReceiptItemCorrection(kept.Id, kept.Values),
                new ReceiptItemCorrection(
                    edited.Id,
                    ReceiptItemValues.From(
                        edited.Description,
                        quantity: 3m,
                        edited.UnitPrice,
                        totalPrice: 55.50m,
                        edited.VatRate,
                        edited.ProductCode)),
                new ReceiptItemCorrection(
                    Id: null,
                    ReceiptItemValues.From("HANDSKRIVEN RAD", totalPrice: 9.90m)),
            ],
        };

        var result = await world.CorrectAsync(id, user, corrections).ConfigureAwait(true);

        Assert.True(result.IsSuccess);

        var after = await world.LoadAsync(id, user).ConfigureAwait(true);

        Assert.Equal(3, after.Items.Count);
        Assert.Equal([kept.Id, edited.Id], after.Items.Take(2).Select(item => item.Id));

        Assert.False(after.Items[0].WasUserCorrected);
        Assert.Equal(kept.Values, after.Items[0].Values);

        Assert.True(after.Items[1].WasUserCorrected);
        Assert.Equal(3m, after.Items[1].Quantity);
        Assert.Equal(55.50m, after.Items[1].TotalPrice);

        Assert.True(after.Items[2].WasUserCorrected);
        Assert.Equal("HANDSKRIVEN RAD", after.Items[2].Description);
        Assert.NotEqual(kept.Id, after.Items[2].Id);
        Assert.NotEqual(edited.Id, after.Items[2].Id);
    }

    [RequiresSqlServerFact]
    public async Task Two_receipts_corrected_to_the_same_new_shop_name_resolve_onto_one_merchant_row()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var first = await world.UploadAsync(user).ConfigureAwait(true);
        world.Analyzer.Answer(first, ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(5, ADay)));
        await world.ProcessAsync(first, user).ConfigureAwait(true);

        var second = await world.UploadAsync(user).ConfigureAwait(true);
        world.Analyzer.Answer(second, ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(5, ADay)));
        await world.ProcessAsync(second, user).ConfigureAwait(true);

        const string CorrectedName = "7-Eleven Sergels Torg";

        Assert.True((await Retype(world, first, user, CorrectedName).ConfigureAwait(true)).IsSuccess);
        Assert.True((await Retype(world, second, user, CorrectedName).ConfigureAwait(true)).IsSuccess);

        var firstAfter = await world.LoadAsync(first, user).ConfigureAwait(true);
        var secondAfter = await world.LoadAsync(second, user).ConfigureAwait(true);

        Assert.NotNull(firstAfter.MerchantId);
        Assert.Equal(firstAfter.MerchantId, secondAfter.MerchantId);
    }

    [RequiresSqlServerFact]
    public async Task Two_readings_of_the_same_real_shop_on_the_same_day_score_the_fuzzy_ceiling()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var first = await world.UploadAsync(user).ConfigureAwait(true);
        world.Analyzer.Answer(first, ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(3, ADay)));
        await world.ProcessAsync(first, user).ConfigureAwait(true);

        world.Clock.Advance(TimeSpan.FromMinutes(1));

        var second = await world.UploadAsync(user).ConfigureAwait(true);
        world.Analyzer.Answer(second, ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(3, ADay)));
        await world.ProcessAsync(second, user).ConfigureAwait(true);

        var flag = Assert.Single(await world.DuplicateFlagsAsync(second).ConfigureAwait(true));

        Assert.Equal(first, flag.MatchedReceiptId);
        Assert.Equal(DuplicateMatchKind.Fuzzy, flag.Kind);
        Assert.Equal(DuplicateResolution.Pending, flag.Resolution);
        Assert.Equal(FuzzyDuplicateCriteria.BestScore, flag.Score);

        Assert.Empty(await world.DuplicateFlagsAsync(first).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task Two_readings_of_the_same_real_shop_a_day_apart_score_one_day_penalty_lower()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var first = await world.UploadAsync(user).ConfigureAwait(true);
        world.Analyzer.Answer(first, ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(3, ADay)));
        await world.ProcessAsync(first, user).ConfigureAwait(true);

        world.Clock.Advance(TimeSpan.FromMinutes(1));

        var second = await world.UploadAsync(user).ConfigureAwait(true);
        world.Analyzer.Answer(
            second,
            ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(3, ADay.AddDays(1))));
        await world.ProcessAsync(second, user).ConfigureAwait(true);

        var flag = Assert.Single(await world.DuplicateFlagsAsync(second).ConfigureAwait(true));

        Assert.Equal(
            FuzzyDuplicateCriteria.BestScore - FuzzyDuplicateCriteria.DayPenalty,
            flag.Score);
    }

    [RequiresSqlServerFact]
    public async Task No_two_of_the_six_real_samples_are_flagged_against_each_other()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var ids = new List<ReceiptId>();

        for (var index = 0; index < SwedishSampleReceipts.Count; index++)
        {
            var id = await world.UploadAsync(user).ConfigureAwait(true);

            world.Analyzer.Answer(id, ReceiptAnalysisResult.Succeeded(SwedishSampleReceipts.Sample(index, ADay)));

            await world.ProcessAsync(id, user).ConfigureAwait(true);

            ids.Add(id);

            world.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        foreach (var id in ids)
        {
            Assert.Empty(await world.DuplicateFlagsAsync(id).ConfigureAwait(true));
        }
    }

    private static Task<PipelineWorld> NewWorldAsync(SqlServerDatabase database) =>
        PipelineWorld.CreateAsync(database, monthlyPageLimit: 100, defaultUserMonthlyPages: 100);

    private Task<PipelineWorld> NewWorldAsync() => NewWorldAsync(_database);

    private static ReceiptCorrections WholeReceiptOf(Receipt receipt) => new()
    {
        Merchant = receipt.Merchant?.Value,
        TransactionDate = receipt.TransactionDate?.Value,
        TransactionTime = receipt.TransactionTime?.Value,
        CurrencyCode = receipt.CurrencyCode,
        Subtotal = receipt.Subtotal?.Value.Amount,
        TotalTax = receipt.TotalTax?.Value.Amount,
        Tip = receipt.Tip?.Value.Amount,
        Total = receipt.Total?.Value.Amount,
        Items = [.. receipt.Items.Select(item => new ReceiptItemCorrection(item.Id, item.Values))],
    };

    private static async Task<Result> Retype(
        PipelineWorld world,
        ReceiptId id,
        Guid userId,
        string merchantName)
    {
        var receipt = await world.LoadAsync(id, userId).ConfigureAwait(true);

        return await world
            .CorrectAsync(id, userId, WholeReceiptOf(receipt) with { Merchant = MerchantName.From(merchantName) })
            .ConfigureAwait(true);
    }
}
