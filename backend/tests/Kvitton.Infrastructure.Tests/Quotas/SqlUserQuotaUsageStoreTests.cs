using Kvitton.Domain.Quotas;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kvitton.Infrastructure.Tests.Quotas;

[Collection(SqlServerCollection.Name)]
public class SqlUserQuotaUsageStoreTests
{
    private const string PeriodKey = "2026-09";

    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public SqlUserQuotaUsageStoreTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task It_opens_and_persists_a_row_with_nothing_used_reserved_or_overridden()
    {
        var userId = await SeedUserAsync("open").ConfigureAwait(true);

        UserQuotaUsage usage;

        await using (var context = _database.CreateContext())
        {
            var store = new SqlUserQuotaUsageStore(context, NullLogger<SqlUserQuotaUsageStore>.Instance);

            usage = await store.FindOrOpenAsync(userId, PeriodKey, Noon).ConfigureAwait(true);
        }

        Assert.Equal(userId, usage.UserId);
        Assert.Equal(PeriodKey, usage.PeriodKey);
        Assert.Equal(0, usage.PagesUsed);
        Assert.Equal(0, usage.PagesReserved);
        Assert.Null(usage.CapOverride);
        Assert.Equal(0, usage.BonusPages);

        await using var verify = _database.CreateContext();

        var persisted = await verify.UserQuotaUsages
            .AsNoTracking()
            .SingleAsync(row => row.UserId == userId && row.PeriodKey == PeriodKey)
            .ConfigureAwait(true);

        Assert.Equal(usage.Id, persisted.Id);
    }

    [RequiresSqlServerFact]
    public async Task It_finds_the_existing_row_rather_than_opening_a_second_one()
    {
        var userId = await SeedUserAsync("find").ConfigureAwait(true);

        var existing = UserQuotaUsage.Open(Guid.NewGuid(), userId, PeriodKey, Noon);
        existing.OverrideCap(30, Noon);

        await using (var seed = _database.CreateContext())
        {
            seed.UserQuotaUsages.Add(existing);
            await seed.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var context = _database.CreateContext();
        var store = new SqlUserQuotaUsageStore(context, NullLogger<SqlUserQuotaUsageStore>.Instance);

        var usage = await store.FindOrOpenAsync(userId, PeriodKey, Noon).ConfigureAwait(true);

        Assert.Equal(existing.Id, usage.Id);
        Assert.Equal(30, usage.CapOverride);

        await using var verify = _database.CreateContext();

        var count = await verify.UserQuotaUsages
            .CountAsync(row => row.UserId == userId && row.PeriodKey == PeriodKey)
            .ConfigureAwait(true);

        Assert.Equal(1, count);
    }

    [RequiresSqlServerFact]
    public async Task Two_callers_racing_to_open_the_same_missing_row_still_leave_exactly_one()
    {
        var userId = await SeedUserAsync("race").ConfigureAwait(true);

        await using var contextA = _database.CreateContext();
        await using var contextB = _database.CreateContext();

        var storeA = new SqlUserQuotaUsageStore(contextA, NullLogger<SqlUserQuotaUsageStore>.Instance);
        var storeB = new SqlUserQuotaUsageStore(contextB, NullLogger<SqlUserQuotaUsageStore>.Instance);

        var results = await Task.WhenAll(
            storeA.FindOrOpenAsync(userId, PeriodKey, Noon),
            storeB.FindOrOpenAsync(userId, PeriodKey, Noon)).ConfigureAwait(true);

        Assert.Equal(results[0].Id, results[1].Id);

        await using var verify = _database.CreateContext();

        var count = await verify.UserQuotaUsages
            .CountAsync(row => row.UserId == userId && row.PeriodKey == PeriodKey)
            .ConfigureAwait(true);

        Assert.Equal(1, count);
    }

    private async Task<Guid> SeedUserAsync(string tag)
    {
        var id = Guid.NewGuid();
        var email = $"quotastore-{tag}-{Guid.NewGuid():N}@kvitton.test";

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(email)
        {
            Id = id,
            Email = email,
            NormalizedUserName = email.ToUpperInvariant(),
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }
}
