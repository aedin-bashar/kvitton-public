using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Tests.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class GetAdminHealthTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_empty_healthy_deployment_answers_with_zeros_and_no_pending_migrations()
    {
        var world = new World();

        var view = (await world.GetAsync()).Value;

        Assert.Equal(0, view.Database.TotalBytes);
        Assert.Equal(0, view.Database.ImageStorageBytes);
        Assert.Empty(view.Database.LargestTables);
        Assert.True(view.Migrations.IsCurrent);
        Assert.Null(view.Migrations.LatestAppliedMigration);
        Assert.Empty(view.Migrations.PendingMigrations);
        Assert.Equal("Fake", view.AnalysisProvider.Provider);
        Assert.False(view.AnalysisProvider.AzureEndpointConfigured);
        Assert.False(view.AnalysisProvider.AzureApiKeyConfigured);
        Assert.Equal(1, world.ReadModel.ReadCount);
    }

    [Fact]
    public async Task The_database_figures_and_migration_state_pass_through_unchanged()
    {
        var world = new World();

        world.ReadModel.Data = new AdminHealthData(
            new AdminHealthDatabase(
                TotalBytes: 1_975_684_120,
                ImageStorageBytes: 1_718_878_310,
                LargestTables:
                [
                    new AdminHealthTableSize("ReceiptImages", 1_718_878_310),
                    new AdminHealthTableSize("ReceiptItems", 148_897_792),
                ]),
            new AdminHealthMigrations(
                IsCurrent: false,
                LatestAppliedMigration: "20260831172025_ReceiptReturnDeadline",
                PendingMigrations: ["20260902174959_AuditLogEntries"]),
            new AdminHealthAnalysisProvider(
                "AzureDocumentIntelligence",
                AzureEndpointConfigured: true,
                AzureApiKeyConfigured: true));

        var view = (await world.GetAsync()).Value;

        Assert.Equal(1_975_684_120, view.Database.TotalBytes);
        Assert.Equal(1_718_878_310, view.Database.ImageStorageBytes);
        Assert.Equal(2, view.Database.LargestTables.Count);
        Assert.Equal("ReceiptImages", view.Database.LargestTables[0].TableName);

        Assert.False(view.Migrations.IsCurrent);
        Assert.Equal("20260831172025_ReceiptReturnDeadline", view.Migrations.LatestAppliedMigration);
        Assert.Equal(["20260902174959_AuditLogEntries"], view.Migrations.PendingMigrations);

        Assert.Equal("AzureDocumentIntelligence", view.AnalysisProvider.Provider);
        Assert.True(view.AnalysisProvider.AzureEndpointConfigured);
        Assert.True(view.AnalysisProvider.AzureApiKeyConfigured);
    }

    [Fact]
    public async Task The_largest_tables_list_is_capped_at_ten()
    {
        var world = new World();

        var tables = Enumerable.Range(1, 15)
            .Select(index => new AdminHealthTableSize($"Table{index}", 15 - index))
            .ToArray();

        world.ReadModel.Data = world.ReadModel.Data with
        {
            Database = world.ReadModel.Data.Database with { LargestTables = tables },
        };

        var view = (await world.GetAsync()).Value;

        Assert.Equal(10, view.Database.LargestTables.Count);
        Assert.Equal("Table1", view.Database.LargestTables[0].TableName);
        Assert.Equal("Table10", view.Database.LargestTables[^1].TableName);
    }

    [Fact]
    public async Task Every_worker_is_listed_and_one_that_has_not_run_is_null()
    {
        var world = new World();

        world.Heartbeats.Set(WorkerNames.ReceiptProcessing, Now.AddSeconds(-42), succeeded: true);

        var view = (await world.GetAsync()).Value;

        Assert.Equal(WorkerNames.All, view.Workers.Select(worker => worker.Name).ToArray());

        var processing = Assert.Single(view.Workers, worker => worker.Name == WorkerNames.ReceiptProcessing);
        Assert.Equal(Now.AddSeconds(-42), processing.LastRunAtUtc);
        Assert.True(processing.LastRunSucceeded);
        Assert.Equal(42, processing.SecondsSinceLastRun);

        var geocoding = Assert.Single(view.Workers, worker => worker.Name == WorkerNames.MerchantGeocoding);
        Assert.Null(geocoding.LastRunAtUtc);
    }

    [Fact]
    public async Task Uptime_is_measured_from_when_heartbeat_tracking_began()
    {
        var world = new World();

        world.Heartbeats.SetStart(Now.AddHours(-5));

        var view = (await world.GetAsync()).Value;

        Assert.Equal(Now.AddHours(-5), view.StartedAtUtc);
        Assert.Equal(TimeSpan.FromHours(5), view.Uptime);
        Assert.Equal(Now, view.GeneratedAtUtc);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IAdminHealthReadModel>(ReadModel);
            services.AddSingleton<IWorkerHeartbeatRegistry>(Heartbeats);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminHealthReadModel ReadModel { get; } = new();

        public FakeWorkerHeartbeatRegistry Heartbeats { get; } = new(Now);

        public Task<Result<AdminHealthView>> GetAsync(CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new GetAdminHealth(), cancellationToken);
    }
}
