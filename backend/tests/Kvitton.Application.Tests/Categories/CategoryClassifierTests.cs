using Kvitton.Application.Categories;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Categories;

public class CategoryClassifierTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly DateTimeOffset UploadedAt = new(2026, 8, 25, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ReadAt = UploadedAt.AddMinutes(1);

    private static readonly CategoryId Livsmedel = new(Guid.NewGuid());

    private static readonly CategoryId Drycker = new(Guid.NewGuid());

    private static readonly CategoryId Snacks = new(Guid.NewGuid());

    [Fact]
    public async Task It_asks_for_this_receipts_own_user_rules_and_every_system_rule()
    {
        var world = new World();

        await world.ClassifyAsync(Read());

        Assert.Equal([UserId], world.CategoryRules.UserRulesAskedFor);
        Assert.Equal(1, world.CategoryRules.SystemRulesCalls);
    }

    [Fact]
    public async Task A_receipt_with_no_merchant_is_still_categorised()
    {
        var world = new World();
        var receipt = ReadWithNoMerchant();

        await world.ClassifyAsync(receipt);

        Assert.Equal(Category.FallbackId, receipt.CategoryId);
    }

    [Fact]
    public async Task A_system_rule_s_decision_is_cached_onto_a_merchant_with_no_default_yet()
    {
        var world = new World();

        var rule = CategoryRule.CreateSystem(
            new CategoryRuleId(Guid.NewGuid()),
            Livsmedel,
            CategoryRuleMatchType.MerchantContains,
            "ica",
            priority: 1,
            UploadedAt);
        world.CategoryRules.SystemRules.Add(rule);

        var receipt = Read("ICA Maxi Sickla");
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi Sickla"), UploadedAt);

        await world.ClassifyAsync(receipt, merchant);

        Assert.Equal(Livsmedel, receipt.CategoryId);
        Assert.Equal(Livsmedel, merchant.DefaultCategoryId);

        Assert.Equal(1, rule.TimesApplied);
    }

    [Fact]
    public async Task A_merchant_that_already_has_a_default_keeps_it_even_when_a_rule_disagrees()
    {
        var world = new World();

        var rule = CategoryRule.CreateSystem(
            new CategoryRuleId(Guid.NewGuid()),
            Livsmedel,
            CategoryRuleMatchType.MerchantContains,
            "ica",
            priority: 1,
            UploadedAt);
        world.CategoryRules.SystemRules.Add(rule);

        var receipt = Read("ICA Maxi Sickla");
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi Sickla"), UploadedAt);
        merchant.SetDefaultCategory(Drycker);

        await world.ClassifyAsync(receipt, merchant);

        Assert.Equal(Drycker, receipt.CategoryId);
        Assert.Equal(Drycker, merchant.DefaultCategoryId);

        Assert.Equal(0, rule.TimesApplied);
    }

    [Fact]
    public async Task A_personal_rule_that_decides_the_category_has_its_TimesApplied_incremented()
    {
        var world = new World();

        var userRule = CategoryRule.CreateUserRule(
            new CategoryRuleId(Guid.NewGuid()),
            UserId,
            Snacks,
            "ica maxi sickla",
            UploadedAt);
        world.CategoryRules.UserRules.Add(userRule);

        var receipt = Read("ICA Maxi Sickla");
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi Sickla"), UploadedAt);

        await world.ClassifyAsync(receipt, merchant);

        Assert.Equal(Snacks, receipt.CategoryId);
        Assert.Equal(1, userRule.TimesApplied);

        Assert.Null(merchant.DefaultCategoryId);
    }

    [Fact]
    public async Task Falling_back_does_not_create_a_shared_default()
    {
        var world = new World();
        var merchant = Merchant.FirstSeen(MerchantName.From("Unknown shop"), UploadedAt);
        await world.ClassifyAsync(Read("Unknown shop"), merchant);
        Assert.Null(merchant.DefaultCategoryId);
    }

    [Fact]
    public async Task An_item_winner_does_not_classify_every_future_basket_at_a_mixed_retailer()
    {
        var world = new World();
        world.CategoryRules.SystemRules.Add(CategoryRule.CreateSystem(new CategoryRuleId(Guid.NewGuid()),
            Livsmedel, CategoryRuleMatchType.ItemContains, "potatis", 1, UploadedAt));
        var receipt = Read("Mixed shop");
        receipt.RecordExtraction(new ReceiptReading
        {
            Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("Mixed shop"), 0.99m),
            Items = [new ReceiptItemReading(ReceiptItemValues.From("Potatis", 1m, 10m, 10m), 0.99m)],
        }, ReadAt);
        var merchant = Merchant.FirstSeen(MerchantName.From("Mixed shop"), UploadedAt);
        await world.ClassifyAsync(receipt, merchant);
        Assert.Equal(Livsmedel, receipt.CategoryId);
        Assert.Null(merchant.DefaultCategoryId);
        var next = Read("Mixed shop");
        await world.ClassifyAsync(next, merchant);
        Assert.Equal(Category.FallbackId, next.CategoryId);
    }

    [Fact]
    public async Task A_receipt_is_required()
    {
        var world = new World();

        await Assert.ThrowsAsync<ArgumentNullException>(() => world.ClassifyAsync(null!));
    }

    private static Receipt Read(string? merchantName = null)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);

        receipt.Queue(UploadedAt.AddSeconds(1));
        receipt.BeginProcessing(UploadedAt.AddSeconds(11));

        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = merchantName is null
                    ? null
                    : ExtractedField<MerchantName>.Extracted(MerchantName.From(merchantName), 0.9m),
            },
            ReadAt);

        return receipt;
    }

    private static Receipt ReadWithNoMerchant() => Read(merchantName: null);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<ICategoryRuleRepository>(CategoryRules);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeCategoryRuleRepository CategoryRules { get; } = new();

        private ICategoryClassifier Classifier =>
            _provider.CreateScope().ServiceProvider.GetRequiredService<ICategoryClassifier>();

        public Task ClassifyAsync(Receipt receipt, Merchant? merchant = null) =>
            Classifier.ClassifyAsync(receipt, merchant, ReadAt);
    }
}
