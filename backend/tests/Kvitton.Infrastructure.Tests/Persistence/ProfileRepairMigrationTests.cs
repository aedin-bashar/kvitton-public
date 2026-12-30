using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class ProfileRepairMigrationTests(SqlServerDatabase database)
{
    [RequiresSqlServerFact]
    public async Task Upgrade_fills_only_missing_profiles()
    {
        var connection = new SqlConnectionStringBuilder(database.ConnectionString)
        {
            InitialCatalog = $"Kvitton_Test_ProfileUpgrade_{Guid.NewGuid():N}",
        }.ConnectionString;

        try
        {
            await using var context = SqlServerDatabase.CreateContext(connection);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync("ExplicitReturnWindow");
            var missing = Guid.NewGuid();
            var existing = Guid.NewGuid();
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [Users] ([Id], [EmailConfirmed], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
                VALUES ({missing}, 0, 0, 0, 0, 0);
                """);
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [Users] ([Id], [EmailConfirmed], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
                VALUES ({existing}, 0, 0, 0, 0, 0);
                """);
            var original = new UserProfile
            {
                UserId = existing,
                DisplayName = "Existing",
                HomeCity = "Lund",
                LanguageCode = "en",
                CurrencyCode = "EUR",
                CreatedAtUtc = DateTimeOffset.UtcNow,
                UpdatedAtUtc = DateTimeOffset.UtcNow,
            };
            context.UserProfiles.Add(original);
            await context.SaveChangesAsync();

            await migrator.MigrateAsync();
            var rows = await context.UserProfiles.AsNoTracking().ToListAsync();
            var added = Assert.Single(rows, row => row.UserId == missing);
            Assert.Equal("sv", added.LanguageCode);
            Assert.Equal("SEK", added.CurrencyCode);
            Assert.Empty(added.DisplayName);
            Assert.Null(added.HomeCity);
            Assert.Equivalent(original, Assert.Single(rows, row => row.UserId == existing));
        }
        finally
        {
            await SqlServerDatabase.DropAsync(connection);
        }
    }
}
