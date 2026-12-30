using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Tests.Budgets;
using Kvitton.Domain.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class UpdateAdminCategoryRuleTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-00000000000d");
    private static readonly DateTimeOffset Now = new(2026, 9, 24, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_rule_is_admin_rule_not_found_and_nothing_is_saved()
    {
        var world = new World();

        var result = await world.UpdateAsync(Command(CategoryRuleId.New(), CategoryId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.RuleNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task A_users_own_learned_rule_is_admin_rule_not_found()
    {
        var world = new World();

        var learned = world.Rules.Seed(CategoryRule.CreateUserRule(
            CategoryRuleId.New(), Guid.NewGuid(), CategoryId.New(), "ica maxi sickla", Now));

        var result = await world.UpdateAsync(Command(learned.Id, CategoryId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.RuleNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_unknown_target_category_is_admin_category_not_found()
    {
        var world = new World();

        var category = world.Categories.Seed(Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));
        var rule = world.Rules.Seed(CategoryRule.CreateSystem(
            CategoryRuleId.New(), category.Id, CategoryRuleMatchType.MerchantContains, "ica", 1, Now));

        var result = await world.UpdateAsync(Command(rule.Id, CategoryId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.CategoryNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_edit_re_points_re_types_and_audits_the_action()
    {
        var world = new World();

        var groceries = world.Categories.Seed(Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));
        var fuel = world.Categories.Seed(Category.CreateSystem(
            CategoryId.New(), "drivmedel", "Drivmedel", "Fuel", "fuel", "#f97316", 2));
        var rule = world.Rules.Seed(CategoryRule.CreateSystem(
            CategoryRuleId.New(), groceries.Id, CategoryRuleMatchType.MerchantContains, "circle k", 8, Now));

        var result = await world.UpdateAsync(new UpdateAdminCategoryRule(
            Admin, "chefen@kvitton.test", "203.0.113.13", rule.Id, fuel.Id,
            CategoryRuleMatchType.MerchantExact, "Circle K", Priority: 8));

        Assert.True(result.IsSuccess);
        Assert.Equal(fuel.Id, rule.CategoryId);
        Assert.Equal(CategoryRuleMatchType.MerchantExact, rule.MatchType);
        Assert.Equal("circle k", rule.Pattern);
        Assert.Equal(1, world.UnitOfWork.Saves);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.rule.updated", entry.Action);
        Assert.Equal(rule.Id.ToString(), entry.TargetId);
    }

    private static UpdateAdminCategoryRule Command(CategoryRuleId ruleId, CategoryId categoryId) => new(
        Admin, "chefen@kvitton.test", "203.0.113.13", ruleId, categoryId,
        CategoryRuleMatchType.MerchantContains, "ica", Priority: 1);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminCategoryStore>(Categories);
            services.AddSingleton<IAdminCategoryRuleStore>(Rules);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminCategoryStore Categories { get; } = new();

        public FakeAdminCategoryRuleStore Rules { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<AdminCategoryRuleSummary>> UpdateAsync(
            UpdateAdminCategoryRule command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
