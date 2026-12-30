using Kvitton.Application.Admin;
using Kvitton.Infrastructure.BackgroundProcessing;
using Kvitton.Infrastructure.Geocoding;
using Kvitton.Infrastructure.Quotas;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

public class BackgroundProcessingRegistrationTests
{
    [Fact]
    public void The_cadence_defaults_to_the_specifications()
    {
        var options = Resolve(Configuration());

        Assert.Equal(10, options.ProcessingPollSeconds);
        Assert.Equal(15, options.StuckReceiptTimeoutMinutes);
        Assert.True(options.Enabled);
    }

    [Fact]
    public void All_three_settings_are_read_from_configuration()
    {
        var options = Resolve(Configuration(new Dictionary<string, string?>
        {
            ["BackgroundProcessing:ProcessingPollSeconds"] = "30",
            ["BackgroundProcessing:StuckReceiptTimeoutMinutes"] = "45",
            ["BackgroundProcessing:Enabled"] = "false",
        }));

        Assert.Equal(30, options.ProcessingPollSeconds);
        Assert.Equal(45, options.StuckReceiptTimeoutMinutes);
        Assert.False(options.Enabled);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1441")]
    public void A_timeout_outside_the_allowed_range_stops_the_deployment(string minutes) =>
        Assert.Throws<OptionsValidationException>(
            () => Resolve(Configuration(new Dictionary<string, string?>
            {
                ["BackgroundProcessing:StuckReceiptTimeoutMinutes"] = minutes,
            })));

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("3601")]
    public void A_cadence_outside_the_allowed_range_stops_the_deployment(string seconds) =>
        Assert.Throws<OptionsValidationException>(
            () => Resolve(Configuration(new Dictionary<string, string?>
            {
                ["BackgroundProcessing:ProcessingPollSeconds"] = seconds,
            })));

    [Fact]
    public void Shutdown_allows_the_longest_provider_call_and_persistence()
    {
        using var services = Build(Configuration());
        var host = services.GetRequiredService<IOptions<HostOptions>>().Value;

        Assert.Equal(TimeSpan.FromSeconds(330), host.ShutdownTimeout);
    }

    [Fact]
    public void The_worker_is_hosted()
    {
        var services = Build(Configuration());

        Assert.Single(services.GetServices<IHostedService>().OfType<ReceiptProcessingWorker>());
    }

    [Fact]
    public void Turning_processing_off_does_not_remove_the_worker()
    {
        var services = Build(Configuration(new Dictionary<string, string?>
        {
            ["BackgroundProcessing:Enabled"] = "false",
        }));

        Assert.Single(services.GetServices<IHostedService>().OfType<ReceiptProcessingWorker>());
    }

    [Fact]
    public void The_worker_is_a_singleton()
    {
        var services = Build(Configuration());

        var first = services.GetServices<IHostedService>().OfType<ReceiptProcessingWorker>().Single();
        var again = services.GetServices<IHostedService>().OfType<ReceiptProcessingWorker>().Single();

        Assert.Same(first, again);
    }

    [Fact]
    public void The_waiting_receipt_scheduler_is_hosted()
    {
        var services = Build(Configuration());

        Assert.Single(services.GetServices<IHostedService>().OfType<WaitingReceiptScheduler>());
    }

    [Fact]
    public void Turning_processing_off_does_not_remove_the_scheduler()
    {
        var services = Build(Configuration(new Dictionary<string, string?>
        {
            ["BackgroundProcessing:Enabled"] = "false",
        }));

        Assert.Single(services.GetServices<IHostedService>().OfType<WaitingReceiptScheduler>());
    }

    [Fact]
    public void The_scheduler_resolves_on_the_specifications_cadence_without_the_quota_section()
    {
        var services = Build(Configuration());

        Assert.Single(services.GetServices<IHostedService>().OfType<WaitingReceiptScheduler>());

        Assert.Equal(
            15,
            services.GetRequiredService<IOptions<ReceiptAnalysisQuotaOptions>>()
                .Value
                .RetryCheckIntervalMinutes);
    }

    [Fact]
    public void The_quota_renewal_worker_is_hosted()
    {
        var services = Build(Configuration());

        Assert.Single(services.GetServices<IHostedService>().OfType<QuotaRenewalWorker>());
    }

    [Fact]
    public void Turning_processing_off_does_not_remove_the_renewal_worker()
    {
        var services = Build(Configuration(new Dictionary<string, string?>
        {
            ["BackgroundProcessing:Enabled"] = "false",
        }));

        Assert.Single(services.GetServices<IHostedService>().OfType<QuotaRenewalWorker>());
    }

    [Fact]
    public void The_stuck_receipt_recovery_worker_is_hosted()
    {
        var services = Build(Configuration());

        Assert.Single(services.GetServices<IHostedService>().OfType<StuckReceiptRecoveryWorker>());
    }

    [Fact]
    public void Turning_processing_off_does_not_remove_the_recovery_worker()
    {
        var services = Build(Configuration(new Dictionary<string, string?>
        {
            ["BackgroundProcessing:Enabled"] = "false",
        }));

        Assert.Single(services.GetServices<IHostedService>().OfType<StuckReceiptRecoveryWorker>());
    }

    [Fact]
    public void The_merchant_geocoding_worker_is_hosted()
    {
        var services = Build(Configuration());

        Assert.Single(services.GetServices<IHostedService>().OfType<MerchantGeocodingWorker>());
    }

    [Fact]
    public void Turning_processing_off_does_not_remove_the_geocoding_worker()
    {
        var services = Build(Configuration(new Dictionary<string, string?>
        {
            ["BackgroundProcessing:Enabled"] = "false",
        }));

        Assert.Single(services.GetServices<IHostedService>().OfType<MerchantGeocodingWorker>());
    }

    [Fact]
    public void The_geocoding_worker_resolves_on_geocodings_own_default_without_that_section()
    {
        var services = Build(Configuration());

        Assert.Single(services.GetServices<IHostedService>().OfType<MerchantGeocodingWorker>());

        Assert.True(
            services.GetRequiredService<IOptions<GeocodingOptions>>().Value.Enabled);
    }

    [Fact]
    public void The_warranty_reminder_worker_is_hosted()
    {
        var services = Build(Configuration());

        Assert.Single(services.GetServices<IHostedService>().OfType<WarrantyReminderWorker>());
    }

    [Fact]
    public void Turning_processing_off_does_not_remove_the_reminder_worker()
    {
        var services = Build(Configuration(new Dictionary<string, string?>
        {
            ["BackgroundProcessing:Enabled"] = "false",
        }));

        Assert.Single(services.GetServices<IHostedService>().OfType<WarrantyReminderWorker>());
    }

    [Fact]
    public void The_retention_cleanup_worker_is_hosted()
    {
        var services = Build(Configuration());

        Assert.Single(services.GetServices<IHostedService>().OfType<RetentionCleanupWorker>());
        Assert.Single(services.GetServices<IHostedService>().OfType<CategoryRefreshWorker>());
    }

    [Fact]
    public void Turning_processing_off_does_not_remove_the_retention_cleanup_worker()
    {
        var services = Build(Configuration(new Dictionary<string, string?>
        {
            ["BackgroundProcessing:Enabled"] = "false",
        }));

        Assert.Single(services.GetServices<IHostedService>().OfType<RetentionCleanupWorker>());
        Assert.Single(services.GetServices<IHostedService>().OfType<CategoryRefreshWorker>());
    }

    [Fact]
    public void The_worker_heartbeat_registry_is_a_shared_singleton()
    {
        var services = Build(Configuration());

        var registry = Assert.IsType<WorkerHeartbeatRegistry>(
            services.GetRequiredService<IWorkerHeartbeatRegistry>());

        Assert.Same(registry, services.GetRequiredService<IWorkerHeartbeatRegistry>());
    }

    private static IConfiguration Configuration(Dictionary<string, string?>? values = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(values ?? []).Build();

    private static ServiceProvider Build(IConfiguration configuration) =>
        new ServiceCollection()
            .AddLogging()
            .AddKvittonBackgroundProcessing(configuration)
            .BuildServiceProvider();

    private static BackgroundProcessingOptions Resolve(IConfiguration configuration)
    {
        using var services = Build(configuration);

        return services.GetRequiredService<IOptions<BackgroundProcessingOptions>>().Value;
    }
}
