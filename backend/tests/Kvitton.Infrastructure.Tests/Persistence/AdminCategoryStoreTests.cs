using Kvitton.Domain.Categories;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminCategoryStoreTests
{
    private readonly SqlServerDatabase _database;

    public AdminCategoryStoreTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task An_id_that_names_no_row_finds_nothing()
    {
        await using var context = _database.CreateContext();

        var found = await new SqlAdminCategoryStore(context)
            .FindAsync(CategoryId.New())
            .ConfigureAwait(true);

        Assert.Null(found);
    }

    [RequiresSqlServerFact]
    public async Task The_row_found_is_tracked_and_an_edit_persists()
    {
        var run = Guid.NewGuid().ToString("N")[..8];

        var category = Category.CreateSystem(
            CategoryId.New(), run, run, run, "dot", "#94a3b8", 9002);

        await using (var context = _database.CreateContext())
        {
            context.Categories.Add(category);
            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            var tracked = await new SqlAdminCategoryStore(context)
                .FindAsync(category.Id)
                .ConfigureAwait(true);

            tracked!.EditSystem("Ändrat", "Changed", "dot-2", "#16a34a", isActive: false);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var check = _database.CreateContext())
        {
            var reloaded = await new SqlAdminCategoryStore(check)
                .FindAsync(category.Id)
                .ConfigureAwait(true);

            Assert.Equal("Ändrat", reloaded!.NameSv);
            Assert.False(reloaded.IsActive);
        }
    }
}
