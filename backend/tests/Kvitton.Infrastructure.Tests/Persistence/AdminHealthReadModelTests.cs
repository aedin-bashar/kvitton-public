using Kvitton.Application.Admin;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.ReceiptAnalysis;
using Kvitton.Infrastructure.ReceiptAnalysis.AzureDocumentIntelligence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminHealthReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AdminHealthReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task The_schema_is_reported_current_against_the_migrations_SqlServerDatabase_applied()
    {
        var expectedLatest = await LatestAppliedMigrationAsync().ConfigureAwait(true);

        var data = await ReadAsync().ConfigureAwait(true);

        Assert.True(data.Migrations.IsCurrent);
        Assert.Empty(data.Migrations.PendingMigrations);
        Assert.Equal(expectedLatest, data.Migrations.LatestAppliedMigration);
    }

    [RequiresSqlServerFact]
    public async Task The_largest_tables_list_includes_every_user_table()
    {
        var data = await ReadAsync().ConfigureAwait(true);

        Assert.Contains(data.Database.LargestTables, table => table.TableName == "ReceiptImages");
        Assert.Contains(data.Database.LargestTables, table => table.TableName == "Receipts");
        Assert.Contains(data.Database.LargestTables, table => table.TableName == "Users");

        var bytes = data.Database.LargestTables.Select(table => table.Bytes).ToArray();
        Assert.Equal(bytes.OrderDescending(), bytes);

        Assert.True(data.Database.TotalBytes >= data.Database.ImageStorageBytes);
    }

    [RequiresSqlServerFact]
    public async Task Storing_an_image_increases_the_receipt_images_share()
    {
        var before = await ReadAsync().ConfigureAwait(true);

        var owner = await SeedUserAsync().ConfigureAwait(true);
        await SeedReceiptImageAsync(owner, new byte[200_000]).ConfigureAwait(true);

        var after = await ReadAsync().ConfigureAwait(true);

        Assert.True(after.Database.ImageStorageBytes > before.Database.ImageStorageBytes);
        Assert.True(after.Database.TotalBytes > before.Database.TotalBytes);
    }

    [RequiresSqlServerFact]
    public async Task The_fake_provider_reports_no_azure_configuration()
    {
        var data = await ReadAsync(
                new ReceiptAnalysisOptions { Provider = ReceiptAnalysisProvider.Fake },
                new AzureDocumentIntelligenceOptions())
            .ConfigureAwait(true);

        Assert.Equal("Fake", data.AnalysisProvider.Provider);
        Assert.False(data.AnalysisProvider.AzureEndpointConfigured);
        Assert.False(data.AnalysisProvider.AzureApiKeyConfigured);
    }

    [RequiresSqlServerFact]
    public async Task The_azure_provider_reports_endpoint_and_key_presence_without_the_key_itself()
    {
        var data = await ReadAsync(
                new ReceiptAnalysisOptions { Provider = ReceiptAnalysisProvider.AzureDocumentIntelligence },
                new AzureDocumentIntelligenceOptions
                {
                    Endpoint = "https://receipt-analyzer.example.com/",
                    ApiKey = "super-secret-key", // gitleaks:allow
                })
            .ConfigureAwait(true);

        Assert.Equal("AzureDocumentIntelligence", data.AnalysisProvider.Provider);
        Assert.True(data.AnalysisProvider.AzureEndpointConfigured);
        Assert.True(data.AnalysisProvider.AzureApiKeyConfigured);
    }

    private async Task<AdminHealthData> ReadAsync(
        ReceiptAnalysisOptions? analysisOptions = null,
        AzureDocumentIntelligenceOptions? azureOptions = null)
    {
        await using var context = _database.CreateContext();

        var readModel = new SqlAdminHealthReadModel(
            context,
            Options.Create(analysisOptions ?? new ReceiptAnalysisOptions()),
            Options.Create(azureOptions ?? new AzureDocumentIntelligenceOptions()));

        return await readModel.ReadAsync().ConfigureAwait(true);
    }

    private async Task<string?> LatestAppliedMigrationAsync()
    {
        await using var context = _database.CreateContext();

        var applied = await context.Database.GetAppliedMigrationsAsync().ConfigureAwait(true);

        return applied.LastOrDefault();
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"admin-health-{id:N}@kvitton.test";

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

    private async Task SeedReceiptImageAsync(Guid userId, byte[] content)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        await using var context = _database.CreateContext();
        context.Receipts.Add(receipt);

        context.Set<ReceiptImage>().Add(new ReceiptImage
        {
            Id = Guid.NewGuid(),
            ReceiptId = receipt.Id,
            Content = content,
            ContentType = "image/jpeg",
            FileSizeBytes = content.Length,
            FileHash = FileHash.Compute(content),
            UploadedAtUtc = Noon,
        });

        await context.SaveChangesAsync().ConfigureAwait(true);
    }
}
