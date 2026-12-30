using Kvitton.Application.Admin;
using Kvitton.Infrastructure.ReceiptAnalysis;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminHealthReadModel : IAdminHealthReadModel
{
    private const string ReceiptImagesTable = "ReceiptImages";

    private const string TableSizesSql = """
        SELECT
            t.name AS TableName,
            CAST(SUM(a.total_pages) AS bigint) * 8 * 1024 AS Bytes
        FROM sys.tables AS t
        INNER JOIN sys.indexes AS i ON t.object_id = i.object_id
        INNER JOIN sys.partitions AS p ON i.object_id = p.object_id AND i.index_id = p.index_id
        INNER JOIN sys.allocation_units AS a ON p.partition_id = a.container_id
        WHERE t.is_ms_shipped = 0
        GROUP BY t.name
        ORDER BY SUM(a.total_pages) DESC
        """;

    private readonly KvittonDbContext _context;
    private readonly ReceiptAnalysisOptions _analysisOptions;
    private readonly AzureDocumentIntelligenceOptions _azureOptions;

    public SqlAdminHealthReadModel(
        KvittonDbContext context,
        IOptions<ReceiptAnalysisOptions> analysisOptions,
        IOptions<AzureDocumentIntelligenceOptions> azureOptions)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(analysisOptions);
        ArgumentNullException.ThrowIfNull(azureOptions);

        _context = context;
        _analysisOptions = analysisOptions.Value;
        _azureOptions = azureOptions.Value;
    }

    public async Task<AdminHealthData> ReadAsync(CancellationToken cancellationToken = default)
    {
        var tables = await _context.Database
            .SqlQueryRaw<TableSizeRow>(TableSizesSql)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var largestTables = tables
            .Select(row => new AdminHealthTableSize(row.TableName, row.Bytes))
            .ToArray();

        var totalBytes = largestTables.Sum(table => table.Bytes);

        var imageBytes = largestTables
            .SingleOrDefault(table => table.TableName == ReceiptImagesTable)
            ?.Bytes ?? 0;

        var database = new AdminHealthDatabase(totalBytes, imageBytes, largestTables);
        var migrations = await ReadMigrationStatusAsync(cancellationToken).ConfigureAwait(false);
        var provider = ReadAnalysisProviderStatus();

        return new AdminHealthData(database, migrations, provider);
    }

    private async Task<AdminHealthMigrations> ReadMigrationStatusAsync(CancellationToken cancellationToken)
    {
        var applied = await _context.Database
            .GetAppliedMigrationsAsync(cancellationToken)
            .ConfigureAwait(false);

        var pending = await _context.Database
            .GetPendingMigrationsAsync(cancellationToken)
            .ConfigureAwait(false);

        var pendingList = pending.ToArray();

        return new AdminHealthMigrations(
            IsCurrent: pendingList.Length == 0,
            LatestAppliedMigration: applied.LastOrDefault(),
            PendingMigrations: pendingList);
    }

    private AdminHealthAnalysisProvider ReadAnalysisProviderStatus() => new(
        _analysisOptions.Provider.ToString(),
        AzureEndpointConfigured: !string.IsNullOrWhiteSpace(_azureOptions.Endpoint),
        AzureApiKeyConfigured: !string.IsNullOrWhiteSpace(_azureOptions.ApiKey));

    private sealed record TableSizeRow(string TableName, long Bytes);
}
