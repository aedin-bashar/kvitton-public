using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Database;

[Collection(SqlServerCollection.Name)]
public class SqlServerDatabaseTests
{
    private readonly SqlServerDatabase _database;

    public SqlServerDatabaseTests(SqlServerDatabase database)
    {
        _database = database;
    }

    [RequiresSqlServerFact]
    public async Task The_migrations_apply_to_an_empty_server_and_leave_nothing_pending()
    {
        await using var context = _database.CreateContext();

        var applied = await context.Database.GetAppliedMigrationsAsync().ConfigureAwait(true);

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
            applied.Select(name => name[(name.IndexOf('_', StringComparison.Ordinal) + 1)..]));

        Assert.Empty(await context.Database.GetPendingMigrationsAsync().ConfigureAwait(true));
    }
}
