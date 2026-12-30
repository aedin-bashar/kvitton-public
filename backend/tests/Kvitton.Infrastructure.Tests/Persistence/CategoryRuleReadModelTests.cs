using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class CategoryRuleReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public CategoryRuleReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task It_lists_the_callers_learned_rules_resolved_to_the_shop_and_the_category()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);

        await SeedMerchantAsync("ICA Maxi Sickla").ConfigureAwait(true);

        var livsmedelId = await CategoryIdOfAsync("livsmedel").ConfigureAwait(true);
        var restaurangId = await CategoryIdOfAsync("restaurang-cafe").ConfigureAwait(true);

        await SeedRuleAsync(owner, livsmedelId, "ica maxi sickla", Noon).ConfigureAwait(true);

        await SeedRuleAsync(owner, restaurangId, "en butik utan rad", Noon.AddDays(1))
            .ConfigureAwait(true);

        await SeedRuleAsync(stranger, livsmedelId, "willys", Noon).ConfigureAwait(true);

        await using var context = _database.CreateContext();

        var rows = await new SqlCategoryRuleReadModel(context)
            .ListLearnedAsync(owner)
            .ConfigureAwait(true);

        Assert.Equal(2, rows.Count);

        Assert.Equal("en butik utan rad", rows[0].MerchantKey);
        Assert.Null(rows[0].MerchantName);
        Assert.Equal("Restaurang & Café", rows[0].CategoryNameSv);

        Assert.Equal("ica maxi sickla", rows[1].MerchantKey);
        Assert.Equal("ICA Maxi Sickla", rows[1].MerchantName);
        Assert.Equal("Livsmedel", rows[1].CategoryNameSv);
        Assert.Equal("Groceries", rows[1].CategoryNameEn);
        Assert.Equal("#0d9488", rows[1].CategoryColorHex);
        Assert.Equal(0, rows[1].TimesApplied);
    }

    private async Task<CategoryId> CategoryIdOfAsync(string key)
    {
        await using var context = _database.CreateContext();

        return await context.Categories
            .Where(c => c.Key == key)
            .Select(c => c.Id)
            .SingleAsync()
            .ConfigureAwait(true);
    }

    private async Task SeedRuleAsync(
        Guid userId,
        CategoryId categoryId,
        string normalisedKey,
        DateTimeOffset at)
    {
        await using var context = _database.CreateContext();

        new SqlCategoryRuleRepository(context).Add(CategoryRule.CreateUserRule(
            CategoryRuleId.New(), userId, categoryId, normalisedKey, at));

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task SeedMerchantAsync(string name)
    {
        await using var context = _database.CreateContext();

        context.Merchants.Add(Merchant.FirstSeen(MerchantName.From(name), Noon));

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"learned-rule-read-{id:N}@kvitton.test";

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
