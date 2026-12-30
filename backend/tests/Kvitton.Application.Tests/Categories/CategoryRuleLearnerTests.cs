using Kvitton.Application.Categories;
using Kvitton.Domain.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Categories;

public class CategoryRuleLearnerTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly DateTimeOffset At = new(2026, 8, 25, 9, 0, 0, TimeSpan.Zero);

    private static readonly CategoryId Livsmedel = new(Guid.NewGuid());

    private static readonly CategoryId Drycker = new(Guid.NewGuid());

    [Fact]
    public async Task A_first_correction_creates_a_new_exact_rule()
    {
        var world = new World();

        await world.LearnAsync(UserId, Livsmedel, "ica maxi sickla", At);

        var learned = Assert.Single(world.CategoryRules.Added);
        Assert.Equal(CategoryRuleScope.User, learned.Scope);
        Assert.Equal(UserId, learned.UserId);
        Assert.Equal(Livsmedel, learned.CategoryId);
        Assert.Equal(CategoryRuleMatchType.MerchantExact, learned.MatchType);
        Assert.Equal("ica maxi sickla", learned.Pattern);
    }

    [Fact]
    public async Task A_second_correction_of_the_same_shop_updates_the_existing_rule_rather_than_adding_one()
    {
        var world = new World();

        await world.LearnAsync(UserId, Livsmedel, "ica maxi sickla", At);
        await world.LearnAsync(UserId, Drycker, "ica maxi sickla", At.AddDays(1));

        var rule = Assert.Single(world.CategoryRules.Added);
        Assert.Equal(Drycker, rule.CategoryId);
    }

    [Fact]
    public async Task A_correction_for_a_different_shop_is_a_second_rule()
    {
        var world = new World();

        await world.LearnAsync(UserId, Livsmedel, "ica maxi sickla", At);
        await world.LearnAsync(UserId, Drycker, "systembolaget", At);

        Assert.Equal(2, world.CategoryRules.Added.Count);
    }

    [Fact]
    public async Task A_correction_by_a_different_user_for_the_same_shop_is_a_second_rule()
    {
        var world = new World();

        await world.LearnAsync(UserId, Livsmedel, "ica maxi sickla", At);
        await world.LearnAsync(Guid.NewGuid(), Drycker, "ica maxi sickla", At);

        Assert.Equal(2, world.CategoryRules.Added.Count);
    }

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

        private ICategoryRuleLearner Learner =>
            _provider.CreateScope().ServiceProvider.GetRequiredService<ICategoryRuleLearner>();

        public Task LearnAsync(
            Guid userId,
            CategoryId categoryId,
            string normalisedMerchantKey,
            DateTimeOffset nowUtc) =>
            Learner.LearnAsync(userId, categoryId, normalisedMerchantKey, nowUtc);
    }
}
