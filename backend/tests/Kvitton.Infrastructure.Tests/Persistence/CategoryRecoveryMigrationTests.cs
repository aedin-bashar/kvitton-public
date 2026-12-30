using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class CategoryRecoveryMigrationTests(SqlServerDatabase database)
{
    [RequiresSqlServerFact]
    public async Task Upgrade_preserves_uncertain_human_history_but_allows_proven_machine_fallbacks()
    {
        var connection = new SqlConnectionStringBuilder(database.ConnectionString)
        { InitialCatalog = $"Kvitton_Test_CategoryUpgrade_{Guid.NewGuid():N}" }.ConnectionString;
        var now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
        var owner = Guid.NewGuid(); var automatic = Guid.NewGuid(); var edited = Guid.NewGuid();
        var reviewed = Guid.NewGuid(); var unknown = Guid.NewGuid();
        try
        {
            await using var context = SqlServerDatabase.CreateContext(connection);
            var before = context.Database.GetMigrations().Single(name => name.EndsWith("_SelectiveReceiptReanalysis", StringComparison.Ordinal));
            await context.GetService<IMigrator>().MigrateAsync(before);
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [Users] ([Id], [EmailConfirmed], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
                VALUES ({owner}, 0, 0, 0, 0, 0);
                """);
            await context.SaveChangesAsync();
            foreach (var id in new[] { automatic, edited, reviewed, unknown })
            {
                var updated = id == edited ? now.AddHours(1) : now;
                DateTimeOffset? analysed = id == unknown ? null : now;
                DateTimeOffset? confirmed = id == reviewed ? now : null;
                await context.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO [Receipts] ([Id], [UserId], [Status], [CreatedAtUtc], [UpdatedAtUtc],
                        [ProcessingAttemptCount], [AnalyzedAtUtc], [AnalysisProtectedByUser], [ConfirmedAtUtc], [CategoryId])
                    VALUES ({id}, {owner}, 5, {now}, {updated}, 1, {analysed}, 1, {confirmed}, {Category.FallbackId.Value});
                    """);
            }
            await context.GetService<IMigrator>().MigrateAsync();
            var receipts = await context.Receipts.AsNoTracking().Where(receipt => receipt.UserId == owner).ToArrayAsync();
            var machine = Assert.Single(receipts, receipt => receipt.Id.Value == automatic);
            Assert.False(machine.CategoryProtectedByUser); Assert.True(machine.AnalysisProtectedByUser);
            Assert.True(machine.CanRefreshCategory);
            Assert.All(receipts.Where(receipt => receipt.Id.Value != automatic), receipt =>
            {
                Assert.True(receipt.CategoryProtectedByUser); Assert.False(receipt.CanRefreshCategory);
                Assert.Equal(Category.FallbackId, receipt.CategoryId);
            });
            Assert.False(context.Database.HasPendingModelChanges());
        }
        finally { await SqlServerDatabase.DropAsync(connection); }
    }
}
