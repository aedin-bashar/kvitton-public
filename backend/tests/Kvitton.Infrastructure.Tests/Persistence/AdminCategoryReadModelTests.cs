using Kvitton.Application.Admin;
using Kvitton.Domain.Categories;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminCategoryReadModelTests
{
    private readonly SqlServerDatabase _database;

    public AdminCategoryReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Only_system_categories_are_listed_active_and_retired_alike()
    {
        var run = Guid.NewGuid().ToString("N")[..8];

        var system = await SeedSystemAsync($"{run}-system", sortOrder: 500).ConfigureAwait(true);
        await RetireAsync(system.Id).ConfigureAwait(true);

        var owner = await SeedUserAsync().ConfigureAwait(true);
        var personal = Category.CreatePersonal(
            CategoryId.New(), owner, $"{run}-personal", "Personal", "coffee", "#64748b");
        await SaveAsync(personal).ConfigureAwait(true);

        var categories = await ListAsync().ConfigureAwait(true);

        var systemRow = Assert.Single(categories, category => category.Id == system.Id);
        Assert.False(systemRow.IsActive);
        Assert.DoesNotContain(categories, category => category.Id == personal.Id);
    }

    [RequiresSqlServerFact]
    public async Task The_list_is_ordered_by_sort_order()
    {
        var run = Guid.NewGuid().ToString("N")[..8];

        var second = await SeedSystemAsync($"{run}-second", sortOrder: 9001).ConfigureAwait(true);
        var first = await SeedSystemAsync($"{run}-first", sortOrder: 9000).ConfigureAwait(true);

        var categories = await ListAsync().ConfigureAwait(true);

        var firstIndex = categories.ToList().FindIndex(category => category.Id == first.Id);
        var secondIndex = categories.ToList().FindIndex(category => category.Id == second.Id);

        Assert.True(firstIndex < secondIndex);
    }

    private async Task<IReadOnlyList<Category>> ListAsync()
    {
        await using var context = _database.CreateContext();

        return await new SqlAdminCategoryReadModel(context).ListSystemAsync().ConfigureAwait(true);
    }

    private async Task<Category> SeedSystemAsync(string key, int sortOrder)
    {
        var category = Category.CreateSystem(
            CategoryId.New(), key, key, key, "dot", "#94a3b8", sortOrder);

        await SaveAsync(category).ConfigureAwait(true);

        return category;
    }

    private async Task SaveAsync(Category category)
    {
        await using var context = _database.CreateContext();
        context.Categories.Add(category);
        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task RetireAsync(CategoryId id)
    {
        await using var context = _database.CreateContext();

        var tracked = await new SqlAdminCategoryStore(context).FindAsync(id).ConfigureAwait(true);
        tracked!.EditSystem(
            tracked.NameSv, tracked.NameEn, tracked.IconName, tracked.ColorHex, isActive: false);

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"admin-category-{id:N}@kvitton.test";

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
