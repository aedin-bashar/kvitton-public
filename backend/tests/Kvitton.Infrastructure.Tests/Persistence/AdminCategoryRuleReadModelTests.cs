using Kvitton.Application.Admin;
using Kvitton.Domain.Categories;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminCategoryRuleReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AdminCategoryRuleReadModelTests(SqlServerDatabase database) => _database = database;

    [Fact]
    public void The_page_query_never_reads_a_users_own_rule()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>().UseSqlServer().Options;
        using var context = new KvittonDbContext(options);

        var sql = SqlAdminCategoryRuleReadModel.Page(
                context,
                SqlAdminCategoryRuleReadModel.Matching(context, categoryId: null, search: null),
                skip: 0,
                take: 25)
            .ToQueryString();

        Assert.Contains("[CategoryRules]", sql, StringComparison.Ordinal);
        Assert.Contains("Scope", sql, StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task A_users_own_learned_rule_never_appears()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var category = await SeedCategoryAsync(run).ConfigureAwait(true);

        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedSystemRuleAsync(category.Id, $"{run}-system").ConfigureAwait(true);
        await SeedUserRuleAsync(owner, category.Id, $"{run}-user").ConfigureAwait(true);

        var page = await ListAsync(new AdminCategoryRuleListCriteria(
            category.Id, Search: null, Skip: 0, Take: 50)).ConfigureAwait(true);

        Assert.Single(page.Rows);
        Assert.Equal($"{run}-system", page.Rows[0].Pattern);
    }

    [RequiresSqlServerFact]
    public async Task The_pattern_search_narrows_and_the_category_names_are_joined()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var category = await SeedCategoryAsync(run).ConfigureAwait(true);

        await SeedSystemRuleAsync(category.Id, $"{run}-ica").ConfigureAwait(true);
        await SeedSystemRuleAsync(category.Id, $"{run}-coop").ConfigureAwait(true);

        var page = await ListAsync(new AdminCategoryRuleListCriteria(
            CategoryId: null, $"{run}-ica", Skip: 0, Take: 50)).ConfigureAwait(true);

        var row = Assert.Single(page.Rows);
        Assert.Equal($"{run}-ica", row.Pattern);
        Assert.Equal(category.NameSv, row.CategoryNameSv);
        Assert.Equal(category.NameEn, row.CategoryNameEn);
    }

    [RequiresSqlServerFact]
    public async Task The_page_orders_by_priority()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var category = await SeedCategoryAsync(run).ConfigureAwait(true);

        var low = await SeedSystemRuleAsync(category.Id, $"{run}-low", priority: 100).ConfigureAwait(true);
        var high = await SeedSystemRuleAsync(category.Id, $"{run}-high", priority: 1).ConfigureAwait(true);

        var page = await ListAsync(new AdminCategoryRuleListCriteria(
            category.Id, Search: null, Skip: 0, Take: 50)).ConfigureAwait(true);

        Assert.Equal(
            [high.Value, low.Value],
            page.Rows.Select(row => row.Id.Value).ToArray());
    }

    private async Task<AdminCategoryRulePage> ListAsync(AdminCategoryRuleListCriteria criteria)
    {
        await using var context = _database.CreateContext();

        return await new SqlAdminCategoryRuleReadModel(context).ListAsync(criteria).ConfigureAwait(true);
    }

    private async Task<Category> SeedCategoryAsync(string run)
    {
        var category = Category.CreateSystem(
            CategoryId.New(), $"{run}-cat", $"{run}-cat-sv", $"{run}-cat-en", "dot", "#94a3b8", 9003);

        await using var context = _database.CreateContext();
        context.Categories.Add(category);
        await context.SaveChangesAsync().ConfigureAwait(true);

        return category;
    }

    private async Task<CategoryRuleId> SeedSystemRuleAsync(CategoryId categoryId, string pattern, int priority = 1)
    {
        var rule = CategoryRule.CreateSystem(
            CategoryRuleId.New(), categoryId, CategoryRuleMatchType.Regex, pattern, priority, Noon);

        await using var context = _database.CreateContext();
        context.CategoryRules.Add(rule);
        await context.SaveChangesAsync().ConfigureAwait(true);

        return rule.Id;
    }

    private async Task SeedUserRuleAsync(Guid userId, CategoryId categoryId, string normalisedMerchantKey)
    {
        var rule = CategoryRule.CreateUserRule(
            CategoryRuleId.New(), userId, categoryId, normalisedMerchantKey, Noon);

        await using var context = _database.CreateContext();
        context.CategoryRules.Add(rule);
        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"admin-category-rule-{id:N}@kvitton.test";

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(address)
        {
            Id = id,
            Email = address,
            NormalizedUserName = address.ToUpperInvariant(),
            NormalizedEmail = address.ToUpperInvariant(),
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }
}
