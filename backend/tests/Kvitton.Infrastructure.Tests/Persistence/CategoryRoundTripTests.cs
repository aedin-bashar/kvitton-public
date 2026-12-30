using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class CategoryRoundTripTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public CategoryRoundTripTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Exactly_sixteen_system_categories_come_out_of_the_migration()
    {
        await using var context = _database.CreateContext();

        Assert.Equal(16, await context.Categories.CountAsync().ConfigureAwait(true));
        Assert.Equal(16, await context.Categories.CountAsync(c => c.IsSystem).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task Livsmedel_is_there_with_the_values_the_spec_and_the_mockup_agree_on()
    {
        await using var context = _database.CreateContext();

        var livsmedel = await context.Categories
            .AsNoTracking()
            .SingleAsync(c => c.Key == "livsmedel")
            .ConfigureAwait(true);

        Assert.Equal("Livsmedel", livsmedel.NameSv);
        Assert.Equal("Groceries", livsmedel.NameEn);
        Assert.Equal("#0d9488", livsmedel.ColorHex);
        Assert.Equal(1, livsmedel.SortOrder);
        Assert.True(livsmedel.IsSystem);
        Assert.True(livsmedel.IsActive);
        Assert.Null(livsmedel.UserId);
        Assert.Null(livsmedel.ParentCategoryId);
    }

    [RequiresSqlServerFact]
    public async Task A_merchant_can_be_filed_under_a_default_category()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi Categoriseringstest"), Noon);
        Guid livsmedelId;

        await using (var writer = _database.CreateContext())
        {
            livsmedelId = await writer.Categories
                .Where(c => c.Key == "livsmedel")
                .Select(c => c.Id.Value)
                .SingleAsync()
                .ConfigureAwait(true);

            merchant.SetDefaultCategory(new CategoryId(livsmedelId));

            writer.Merchants.Add(merchant);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        var storedCategoryId = await reader.Database
            .SqlQuery<Guid>(
                $"SELECT DefaultCategoryId AS Value FROM Merchants WHERE Id = {merchant.Id.Value}")
            .SingleAsync()
            .ConfigureAwait(true);

        Assert.Equal(livsmedelId, storedCategoryId);
    }

    [RequiresSqlServerFact]
    public async Task A_category_that_a_merchant_defaults_to_cannot_be_deleted()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("Coop Kategoriborttagningstest"), Noon);
        Guid livsmedelId;

        await using (var writer = _database.CreateContext())
        {
            livsmedelId = await writer.Categories
                .Where(c => c.Key == "livsmedel")
                .Select(c => c.Id.Value)
                .SingleAsync()
                .ConfigureAwait(true);

            merchant.SetDefaultCategory(new CategoryId(livsmedelId));

            writer.Merchants.Add(merchant);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var remover = _database.CreateContext();

        remover.Categories.Remove(
            await remover.Categories
                .SingleAsync(c => c.Id == new CategoryId(livsmedelId))
                .ConfigureAwait(true));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => remover.SaveChangesAsync()).ConfigureAwait(true);
    }

    [RequiresSqlServerFact]
    public async Task A_category_repository_finds_a_seeded_row_by_id_and_answers_null_for_none()
    {
        await using var context = _database.CreateContext();

        var livsmedelId = await context.Categories
            .Where(c => c.Key == "livsmedel")
            .Select(c => c.Id)
            .SingleAsync()
            .ConfigureAwait(true);

        var repository = new SqlCategoryRepository(context);

        var found = await repository.FindAsync(livsmedelId).ConfigureAwait(true);
        var missing = await repository.FindAsync(CategoryId.New()).ConfigureAwait(true);

        Assert.NotNull(found);
        Assert.Equal("livsmedel", found.Key);
        Assert.Null(missing);
    }

    [RequiresSqlServerFact]
    public async Task The_category_repository_lists_every_seeded_category_in_sort_order()
    {
        await using var context = _database.CreateContext();

        var repository = new SqlCategoryRepository(context);

        var categories = await repository
            .ListForAsync(Guid.Parse("c0c0c0c0-0000-4000-8000-000000000001"))
            .ConfigureAwait(true);

        Assert.Equal(16, categories.Count);
        Assert.All(categories, category => Assert.True(category.IsSystem));
        Assert.Equal("livsmedel", categories[0].Key);
        Assert.Equal("ovrigt", categories[^1].Key);

        Assert.Equal(
            categories.Select(category => category.SortOrder).OrderBy(order => order),
            categories.Select(category => category.SortOrder));
    }

    [RequiresSqlServerFact]
    public async Task A_personal_category_round_trips_and_is_scoped_to_its_owner()
    {
        var owner = await SeedUserAsync();
        var stranger = await SeedUserAsync();

        var mine = Category.CreatePersonal(
            CategoryId.New(), owner, "Fika på jobbet", "Coffee at work", "coffee", "#64748b");

        await using (var writer = _database.CreateContext())
        {
            new SqlCategoryRepository(writer).Add(mine);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();
        var repository = new SqlCategoryRepository(reader);

        var found = await repository.FindOwnedAsync(mine.Id, owner).ConfigureAwait(true);
        Assert.NotNull(found);
        Assert.Equal("Fika på jobbet", found.NameSv);
        Assert.False(found.IsSystem);
        Assert.Equal(owner, found.UserId);

        Assert.Null(await repository.FindOwnedAsync(mine.Id, stranger).ConfigureAwait(true));

        var forOwner = await repository.ListForAsync(owner).ConfigureAwait(true);
        Assert.Equal(17, forOwner.Count);
        Assert.Contains(forOwner, category => category.Id == mine.Id);

        var forStranger = await repository.ListForAsync(stranger).ConfigureAwait(true);
        Assert.Equal(16, forStranger.Count);
        Assert.DoesNotContain(forStranger, category => category.Id == mine.Id);
    }

    [RequiresSqlServerFact]
    public async Task Retiring_a_personal_category_hides_it_from_the_picker_but_not_the_manage_list()
    {
        var owner = await SeedUserAsync();

        var mine = Category.CreatePersonal(
            CategoryId.New(), owner, "Tillfällig", "Temporary", "tag", "#64748b");

        await using (var writer = _database.CreateContext())
        {
            new SqlCategoryRepository(writer).Add(mine);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var editor = _database.CreateContext())
        {
            var repository = new SqlCategoryRepository(editor);
            var loaded = await repository.FindOwnedAsync(mine.Id, owner).ConfigureAwait(true);

            loaded!.Edit("Tillfällig", "Temporary", "tag", "#0d9488", isActive: false);

            await editor.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();
        var read = new SqlCategoryRepository(reader);

        Assert.DoesNotContain(
            await read.ListForAsync(owner).ConfigureAwait(true),
            category => category.Id == mine.Id);

        var withRetired = await read.ListForAsync(owner, includeRetired: true).ConfigureAwait(true);
        var retired = Assert.Single(withRetired, category => category.Id == mine.Id);
        Assert.False(retired.IsActive);
        Assert.Equal("#0d9488", retired.ColorHex);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"personal-category-{id:N}@kvitton.test";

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
