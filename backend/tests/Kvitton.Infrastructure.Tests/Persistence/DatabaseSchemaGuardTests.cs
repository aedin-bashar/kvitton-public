using Kvitton.Infrastructure.Persistence;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class DatabaseSchemaGuardTests
{
    [Fact]
    public void A_schema_with_nothing_pending_is_current()
    {
        Assert.Null(DatabaseSchemaGuard.DescribeSchemaDrift([]));
    }

    [Fact]
    public void One_pending_migration_is_fatal_and_is_named()
    {
        var drift = DatabaseSchemaGuard.DescribeSchemaDrift(["20260729134934_InitialCreate"]);

        Assert.NotNull(drift);
        Assert.Contains("20260729134934_InitialCreate", drift, StringComparison.Ordinal);
        Assert.Contains("1 migration has not been applied", drift, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_pending_migration_is_named_not_just_the_first()
    {
        var drift = DatabaseSchemaGuard.DescribeSchemaDrift(
            ["20260729134934_InitialCreate", "20260801000000_AddReceipts"]);

        Assert.NotNull(drift);
        Assert.Contains("20260729134934_InitialCreate", drift, StringComparison.Ordinal);
        Assert.Contains("20260801000000_AddReceipts", drift, StringComparison.Ordinal);
        Assert.Contains("2 migrations have not been applied", drift, StringComparison.Ordinal);
    }

    [Fact]
    public void The_message_says_how_to_apply_them()
    {
        var drift = DatabaseSchemaGuard.DescribeSchemaDrift(["20260729134934_InitialCreate"]);

        Assert.NotNull(drift);
        Assert.Contains("dotnet ef database update", drift, StringComparison.Ordinal);
    }
}
