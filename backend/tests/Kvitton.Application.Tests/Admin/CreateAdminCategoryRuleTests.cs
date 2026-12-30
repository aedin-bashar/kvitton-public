using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Tests.Budgets;
using Kvitton.Domain.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class CreateAdminCategoryRuleTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-00000000000c");
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_category_is_admin_category_not_found_and_nothing_is_added()
    {
        var world = new World();

        var result = await world.CreateAsync(Command(CategoryId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.CategoryNotFound, result.Error);
        Assert.Empty(world.Rules.Added);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task A_personal_category_target_is_admin_category_not_found()
    {
        var world = new World();

        var personal = world.Categories.Seed(Category.CreatePersonal(
            CategoryId.New(), Guid.NewGuid(), "Fika", "Coffee break", "coffee", "#8b5e34"));

        var result = await world.CreateAsync(Command(personal.Id));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.CategoryNotFound, result.Error);
        Assert.Empty(world.Rules.Added);
    }

    [Fact]
    public async Task A_merchant_pattern_is_normalised_before_it_is_stored()
    {
        var world = new World();

        var category = world.Categories.Seed(Category.CreateSystem(
            CategoryId.New(), "kladerskor", "Kläder & Skor", "Clothes & Shoes", "shirt", "#ec4899", 5));

        var result = await world.CreateAsync(new CreateAdminCategoryRule(
            Admin, "chefen@kvitton.test", "203.0.113.12", category.Id,
            CategoryRuleMatchType.MerchantContains, "H&M", Priority: 0));

        Assert.True(result.IsSuccess);
        Assert.Equal("h m", result.Value.Pattern);

        var rule = Assert.Single(world.Rules.Added);
        Assert.Equal("h m", rule.Pattern);
        Assert.Equal(CategoryRuleScope.System, rule.Scope);
        Assert.Equal(category.Id, rule.CategoryId);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.rule.created", entry.Action);
        Assert.Equal("CategoryRule", entry.TargetType);
        Assert.Equal(Admin, entry.ActorUserId);
    }

    [Fact]
    public async Task A_regex_pattern_is_stored_as_typed()
    {
        var world = new World();

        var category = world.Categories.Seed(Category.CreateSystem(
            CategoryId.New(), "ovrigt", "Övrigt", "Other", "dot", "#94a3b8", 16));

        var result = await world.CreateAsync(new CreateAdminCategoryRule(
            Admin, "chefen@kvitton.test", "203.0.113.12", category.Id,
            CategoryRuleMatchType.Regex, "^ICA.*", Priority: 0));

        Assert.True(result.IsSuccess);
        Assert.Equal("^ICA.*", result.Value.Pattern);
    }

    [Fact]
    public async Task A_pattern_that_normalises_to_nothing_is_refused()
    {
        var world = new World();

        var category = world.Categories.Seed(Category.CreateSystem(
            CategoryId.New(), "ovrigt", "Övrigt", "Other", "dot", "#94a3b8", 16));

        var result = await world.CreateAsync(new CreateAdminCategoryRule(
            Admin, "chefen@kvitton.test", "203.0.113.12", category.Id,
            CategoryRuleMatchType.MerchantContains, "!!!", Priority: 0));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Rules.Added);
    }

    [Fact]
    public async Task An_empty_pattern_is_refused_before_the_category_is_even_read()
    {
        var world = new World();

        var result = await world.CreateAsync(new CreateAdminCategoryRule(
            Admin, "chefen@kvitton.test", "203.0.113.12", CategoryId.New(),
            CategoryRuleMatchType.MerchantContains, string.Empty, Priority: 0));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Categories.Reads);
    }

    private static CreateAdminCategoryRule Command(CategoryId categoryId) => new(
        Admin, "chefen@kvitton.test", "203.0.113.12", categoryId,
        CategoryRuleMatchType.MerchantContains, "ICA", Priority: 1);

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

        public Task<Result<AdminCategoryRuleSummary>> CreateAsync(
            CreateAdminCategoryRule command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
