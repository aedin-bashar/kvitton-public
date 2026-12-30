using Kvitton.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class MigrationTests
{
    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    [Fact]
    public void The_migrations_are_in_the_expected_order()
    {
        using var context = CreateContext();

        var migrations = context.Database.GetMigrations()
            .Select(name => name[(name.IndexOf('_', StringComparison.Ordinal) + 1)..])
            .ToArray();

        Assert.Equal(
            [
                "InitialCreate",
                "ReceiptTables",
                "ReceiptDuplicateFlags",
                "QuotaTables",
                "ReceiptProcessingAttempts",
                "ExtractedReceiptData",
                "Merchants",
                "Categories",
                "CategoryRules",
                "ReceiptCategorization",
                "ReceiptDeviceLocation",
                "BackfillUserProfiles",
                "ReceiptVatDetailsAndBusinessFlag",
                "ReceiptItemNormalisedNameIndex",
                "Budgets",
                "WarrantyTrackings",
                "ReceiptReturnDeadline",
                "AuditLogEntries",
                "SelectiveReceiptReanalysis",
                "AutomaticCategoryRecovery",
                "ExplicitReturnWindow",
                "RepairMissingUserProfiles",
                "AccountSecurity",
                "TrackRemovedReceiptItems",
            ],
            migrations);
    }

    [Fact]
    public void The_model_and_the_migration_snapshot_agree()
    {
        using var context = CreateContext();

        Assert.False(context.Database.HasPendingModelChanges());
    }
}
