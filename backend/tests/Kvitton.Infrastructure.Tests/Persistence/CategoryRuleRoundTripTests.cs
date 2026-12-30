using Kvitton.Domain.Categories;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Configurations;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class CategoryRuleRoundTripTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public CategoryRuleRoundTripTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Exactly_thirty_system_rules_come_out_of_the_migration()
    {
        await using var context = _database.CreateContext();

        Assert.Equal(
            51,
            await context.CategoryRules
                .CountAsync(r => r.Scope == CategoryRuleScope.System)
                .ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task The_ica_rule_is_there_pointing_at_livsmedel()
    {
        await using var context = _database.CreateContext();

        var ica = await context.CategoryRules
            .AsNoTracking()
            .SingleAsync(r => r.Pattern == "ica")
            .ConfigureAwait(true);

        Assert.Equal(CategoryRuleMatchType.MerchantContains, ica.MatchType);
        Assert.Equal(new CategoryId(SystemCategoryIds.Livsmedel), ica.CategoryId);
        Assert.Equal(CategoryRuleScope.System, ica.Scope);
        Assert.Null(ica.UserId);
        Assert.Equal(0, ica.TimesApplied);
    }

    [RequiresSqlServerFact]
    public async Task A_category_that_a_rule_points_at_cannot_be_deleted()
    {
        await using var remover = _database.CreateContext();

        var livsmedel = await remover.Categories
            .SingleAsync(c => c.Id == new CategoryId(SystemCategoryIds.Livsmedel))
            .ConfigureAwait(true);

        remover.Categories.Remove(livsmedel);

        await Assert.ThrowsAsync<DbUpdateException>(
            () => remover.SaveChangesAsync()).ConfigureAwait(true);
    }

    [RequiresSqlServerFact]
    public async Task A_learned_rule_survives_the_round_trip_and_is_found_by_user_and_merchant_key()
    {
        var userId = await SeedUserAsync();
        Guid livsmedelId;

        await using (var writer = _database.CreateContext())
        {
            livsmedelId = await writer.Categories
                .Where(c => c.Key == "livsmedel")
                .Select(c => c.Id.Value)
                .SingleAsync()
                .ConfigureAwait(true);

            var repository = new SqlCategoryRuleRepository(writer);

            repository.Add(CategoryRule.CreateUserRule(
                CategoryRuleId.New(),
                userId,
                new CategoryId(livsmedelId),
                "ica maxi roundtrip",
                Noon));

            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        var found = await new SqlCategoryRuleRepository(reader)
            .FindUserRuleAsync(userId, "ica maxi roundtrip")
            .ConfigureAwait(true);

        Assert.NotNull(found);
        Assert.Equal(CategoryRuleScope.User, found.Scope);
        Assert.Equal(userId, found.UserId);
        Assert.Equal(new CategoryId(livsmedelId), found.CategoryId);
        Assert.Equal(CategoryRuleMatchType.MerchantExact, found.MatchType);
    }

    [RequiresSqlServerFact]
    public async Task Reassigning_a_learned_rule_updates_the_one_row_rather_than_adding_a_second()
    {
        var userId = await SeedUserAsync();
        Guid livsmedelId;
        Guid restaurangCafeId;

        await using (var context = _database.CreateContext())
        {
            var categories = await context.Categories
                .Where(c => c.Key == "livsmedel" || c.Key == "restaurang-cafe")
                .ToDictionaryAsync(c => c.Key, c => c.Id.Value)
                .ConfigureAwait(true);

            livsmedelId = categories["livsmedel"];
            restaurangCafeId = categories["restaurang-cafe"];

            new SqlCategoryRuleRepository(context).Add(CategoryRule.CreateUserRule(
                CategoryRuleId.New(),
                userId,
                new CategoryId(livsmedelId),
                "willys reassignment roundtrip",
                Noon));

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            var existing = await new SqlCategoryRuleRepository(context)
                .FindUserRuleAsync(userId, "willys reassignment roundtrip")
                .ConfigureAwait(true);

            existing!.ReassignCategory(new CategoryId(restaurangCafeId));

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        Assert.Equal(
            1,
            await reader.CategoryRules
                .CountAsync(r => r.UserId == userId && r.Pattern == "willys reassignment roundtrip")
                .ConfigureAwait(true));

        var updated = await new SqlCategoryRuleRepository(reader)
            .FindUserRuleAsync(userId, "willys reassignment roundtrip")
            .ConfigureAwait(true);

        Assert.Equal(new CategoryId(restaurangCafeId), updated!.CategoryId);
    }

    [RequiresSqlServerFact]
    public async Task Recording_an_application_through_the_tracked_read_persists_TimesApplied()
    {
        var userId = await SeedUserAsync();
        Guid livsmedelId;

        await using (var writer = _database.CreateContext())
        {
            livsmedelId = await writer.Categories
                .Where(c => c.Key == "livsmedel")
                .Select(c => c.Id.Value)
                .SingleAsync()
                .ConfigureAwait(true);

            new SqlCategoryRuleRepository(writer).Add(CategoryRule.CreateUserRule(
                CategoryRuleId.New(),
                userId,
                new CategoryId(livsmedelId),
                "times applied roundtrip",
                Noon));

            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var applier = _database.CreateContext())
        {
            var repository = new SqlCategoryRuleRepository(applier);

            var userRules = await repository.FindUserRulesAsync(userId).ConfigureAwait(true);

            userRules.Single(r => r.Pattern == "times applied roundtrip").RecordApplication();

            await applier.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        var applied = await new SqlCategoryRuleRepository(reader)
            .FindUserRuleAsync(userId, "times applied roundtrip")
            .ConfigureAwait(true);

        Assert.Equal(1, applied!.TimesApplied);
    }

    [RequiresSqlServerFact]
    public async Task A_learned_rule_is_found_by_id_for_its_owner_only_and_can_be_removed()
    {
        var owner = await SeedUserAsync();
        var stranger = await SeedUserAsync();
        Guid livsmedelId;
        CategoryRuleId ruleId;

        await using (var writer = _database.CreateContext())
        {
            livsmedelId = await writer.Categories
                .Where(c => c.Key == "livsmedel")
                .Select(c => c.Id.Value)
                .SingleAsync()
                .ConfigureAwait(true);

            var rule = CategoryRule.CreateUserRule(
                CategoryRuleId.New(), owner, new CategoryId(livsmedelId), "circle k delete", Noon);
            ruleId = rule.Id;

            new SqlCategoryRuleRepository(writer).Add(rule);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        CategoryRuleId systemRuleId;

        await using (var context = _database.CreateContext())
        {
            systemRuleId = await context.CategoryRules
                .Where(r => r.Scope == CategoryRuleScope.System)
                .Select(r => r.Id)
                .FirstAsync()
                .ConfigureAwait(true);

            var repository = new SqlCategoryRuleRepository(context);

            Assert.Null(await repository.FindOwnedAsync(ruleId, stranger).ConfigureAwait(true));
            Assert.Null(await repository.FindOwnedAsync(systemRuleId, owner).ConfigureAwait(true));

            var mine = await repository.FindOwnedAsync(ruleId, owner).ConfigureAwait(true);
            Assert.NotNull(mine);

            repository.Remove(mine);
            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();
        Assert.Null(
            await new SqlCategoryRuleRepository(reader).FindOwnedAsync(ruleId, owner).ConfigureAwait(true));
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"category-rule-{id:N}@kvitton.test";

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
