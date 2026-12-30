namespace Kvitton.Application.Admin;

public interface IAdminHealthReadModel
{
    public Task<AdminHealthData> ReadAsync(CancellationToken cancellationToken = default);
}

public sealed record AdminHealthData(
    AdminHealthDatabase Database,
    AdminHealthMigrations Migrations,
    AdminHealthAnalysisProvider AnalysisProvider);

public sealed record AdminHealthDatabase(
    long TotalBytes,
    long ImageStorageBytes,
    IReadOnlyList<AdminHealthTableSize> LargestTables);

public sealed record AdminHealthTableSize(string TableName, long Bytes);

public sealed record AdminHealthMigrations(
    bool IsCurrent,
    string? LatestAppliedMigration,
    IReadOnlyList<string> PendingMigrations);

public sealed record AdminHealthAnalysisProvider(
    string Provider,
    bool AzureEndpointConfigured,
    bool AzureApiKeyConfigured);
