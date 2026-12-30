using Kvitton.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;

namespace Kvitton.Infrastructure.Tests.Database;

public sealed class SqlServerDatabase : IAsyncLifetime
{
    private const string Image = "mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04";

    private IAsyncDisposable? _container;

    private string? _server;
    private string? _connectionString;

    public string ConnectionString =>
        _connectionString
        ?? throw new InvalidOperationException(
            "No database was created for this test run. "
            + $"A test reaching for one must be marked [{nameof(RequiresSqlServerFactAttribute)}]. "
            + SqlServerTestServer.UnavailableReason);

    public async Task InitializeAsync()
    {
        var server = SqlServerTestServer.Source switch
        {
            SqlServerTestSource.Environment => SqlServerTestServer.EnvironmentConnectionString,
            SqlServerTestSource.Docker => await StartContainerAsync().ConfigureAwait(false),
            _ => null,
        };

        if (server is null)
        {
            return;
        }

        _server = server;
        _connectionString = await CreateDatabaseAsync().ConfigureAwait(false);
    }

    public async Task<string> CreateDatabaseAsync()
    {
        if (_server is null)
        {
            throw new InvalidOperationException(
                "No SQL Server was reached for this test run. "
                + $"A test reaching for one must be marked [{nameof(RequiresSqlServerFactAttribute)}]. "
                + SqlServerTestServer.UnavailableReason);
        }

        var connectionString = new SqlConnectionStringBuilder(_server)
        {
            InitialCatalog = $"Kvitton_Test_{Guid.NewGuid():N}",
            TrustServerCertificate = true,
        }.ConnectionString;

        await using var context = CreateContext(connectionString);

        await context.Database.MigrateAsync().ConfigureAwait(false);

        return connectionString;
    }

    public static async Task DropAsync(string connectionString)
    {
        try
        {
            SqlConnection.ClearAllPools();

            await using var context = CreateContext(connectionString);

            await context.Database.EnsureDeletedAsync().ConfigureAwait(false);
        }
        catch (SqlException)
        {
        }
    }

    public KvittonDbContext CreateContext() => CreateContext(ConnectionString);

    public static KvittonDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new KvittonDbContext(options);
    }

    public async Task DisposeAsync()
    {
        if (_connectionString is not null)
        {
            await DropAsync(_connectionString).ConfigureAwait(false);
        }

        if (_container is not null)
        {
            await _container.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task<string> StartContainerAsync()
    {
        var container = new MsSqlBuilder(Image).Build();

        await container.StartAsync().ConfigureAwait(false);

        _container = container;

        return container.GetConnectionString();
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerDatabase>
{
    public const string Name = "SQL Server";
}
