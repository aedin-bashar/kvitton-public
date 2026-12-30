using Kvitton.Application.Admin;
using Kvitton.Application.Quotas;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.ReceiptAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Quotas;

public static class QuotaServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonQuotas(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<ReceiptAnalysisQuotaOptions>()
            .Bind(configuration.GetSection(ReceiptAnalysisQuotaOptions.SectionName))
            .PostConfigure<IOptions<ReceiptAnalysisOptions>>((quota, analysis) =>
            {
                if (analysis.Value.Provider == ReceiptAnalysisProvider.DocumentAI)
                {
                    quota.EnforceLimits = false;
                }
            })
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddScoped<IQuotaReservationService, SqlQuotaReservationService>();

        services.AddScoped<IQuotaPeriodRenewalService, SqlQuotaPeriodRenewalService>();

        services.AddScoped<IQuotaPeriodExhaustionService, SqlQuotaPeriodExhaustionService>();


        services.AddScoped<IAdminDashboardReadModel, SqlAdminDashboardReadModel>();

        services.AddScoped<IAdminUserReadModel, SqlAdminUserReadModel>();

        services.AddScoped<IAdminQuotaReadModel, SqlAdminQuotaReadModel>();

        services.AddScoped<IAdminSettingsStore, SqlAdminSettingsStore>();

        return services;
    }
}
