using Kvitton.Application.Admin;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public static class BackgroundProcessingServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonBackgroundProcessing(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<BackgroundProcessingOptions>()
            .Bind(configuration.GetSection(BackgroundProcessingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IWorkerHeartbeatRegistry, WorkerHeartbeatRegistry>();

        services.TryAddSingleton<MerchantGeocodingSignal>();

        // Allow the longest supported provider timeout plus time to settle the ledger.
        services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(330));
        services.AddHostedService<ReceiptProcessingWorker>();

        services.AddHostedService<WaitingReceiptScheduler>();

        services.AddHostedService<QuotaRenewalWorker>();

        services.AddHostedService<StuckReceiptRecoveryWorker>();

        services.AddHostedService<MerchantGeocodingWorker>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddHostedService<WarrantyReminderWorker>();

        services.AddHostedService<RetentionCleanupWorker>();
        services.AddHostedService<CategoryRefreshWorker>();

        return services;
    }
}
