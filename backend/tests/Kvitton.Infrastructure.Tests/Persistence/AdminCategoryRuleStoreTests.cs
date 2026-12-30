using Kvitton.Domain.Categories;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminCategoryRuleStoreTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AdminCategoryRuleStoreTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task An_id_that_names_no_row_finds_nothing()
    {
        await using var context = _database.CreateContext();

        var found = await new SqlAdminCategoryRuleStore(context)
            .FindSystemAsync(CategoryRuleId.New())
            .ConfigureAwait(true);

        Assert.Null(found);
    }

    [RequiresSqlServerFact]
    public async Task A_users_own_learned_rule_is_never_handed_back()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var categoryId = await AnyCategoryIdAsync().ConfigureAwait(true);
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var learned = CategoryRule.CreateUserRule(
            CategoryRuleId.New(), owner, categoryId, $"{run}-shop", Noon);

        await using (var context = _database.CreateContext())
        {
            context.CategoryRules.Add(learned);
            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var check = _database.CreateContext();

        var found = await new SqlAdminCategoryRuleStore(check)
            .FindSystemAsync(learned.Id)
            .ConfigureAwait(true);

        Assert.Null(found);
    }

    [RequiresSqlServerFact]
    public async Task An_added_rule_is_findable_after_saving()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var categoryId = await AnyCategoryIdAsync().ConfigureAwait(true);

        var rule = CategoryRule.CreateSystem(
            CategoryRuleId.New(), categoryId, CategoryRuleMatchType.MerchantContains, $"{run}-ica", 1, Noon);

        await using (var context = _database.CreateContext())
        {
            new SqlAdminCategoryRuleStore(context).Add(rule);
            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var check = _database.CreateContext();

        var found = await new SqlAdminCategoryRuleStore(check)
            .FindSystemAsync(rule.Id)
            .ConfigureAwait(true);

        Assert.NotNull(found);
        Assert.Equal($"{run}-ica", found!.Pattern);
    }

    [RequiresSqlServerFact]
    public async Task A_removed_rule_is_gone_after_saving()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var categoryId = await AnyCategoryIdAsync().ConfigureAwait(true);

        var rule = CategoryRule.CreateSystem(
            CategoryRuleId.New(), categoryId, CategoryRuleMatchType.MerchantContains, $"{run}-coop", 1, Noon);

        await using (var context = _database.CreateContext())
        {
            context.CategoryRules.Add(rule);
            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            var store = new SqlAdminCategoryRuleStore(context);
            var tracked = await store.FindSystemAsync(rule.Id).ConfigureAwait(true);

            store.Remove(tracked!);
            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var check = _database.CreateContext();

        var gone = await check.CategoryRules
            .SingleOrDefaultAsync(row => row.Id == rule.Id)
            .ConfigureAwait(true);

        Assert.Null(gone);
    }

    private async Task<CategoryId> AnyCategoryIdAsync()
    {
        await using var context = _database.CreateContext();

        return await context.Categories
            .Select(category => category.Id)
            .FirstAsync()
            .ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"admin-category-rule-store-{id:N}@kvitton.test";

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
