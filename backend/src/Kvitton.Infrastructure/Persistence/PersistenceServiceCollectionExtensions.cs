using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Budgets;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Export;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Application.Profile;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Application.Reminders;
using Kvitton.Application.Retention;
using Kvitton.Application.Returns;
using Kvitton.Application.Search;
using Kvitton.Application.Warranties;
using Kvitton.Infrastructure.Quotas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(KvittonDbContext.ConnectionStringName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"No connection string was found under 'ConnectionStrings:{KvittonDbContext.ConnectionStringName}' " +
                "Set the ConnectionStrings__Kvitton environment variable for the local demo.");
        }

        services.AddDbContext<KvittonDbContext>(options => options.UseSqlServer(connectionString));

        services.AddScoped<IReceiptRepository, SqlReceiptRepository>();
        services.AddScoped<ICategoryRefreshSource, SqlCategoryRefreshSource>();
        services.AddScoped<IMerchantRepository, SqlMerchantRepository>();
        services.AddScoped<IReceiptImageStore, SqlReceiptImageStore>();
        services.AddScoped<IReceiptDuplicateFlagStore, SqlReceiptDuplicateFlagStore>();
        services.AddScoped<IReceiptProcessingAttemptStore, SqlReceiptProcessingAttemptStore>();
        services.AddScoped<ICategoryRuleRepository, SqlCategoryRuleRepository>();

        services.AddScoped<IMerchantInsightsReadModel, SqlMerchantInsightsReadModel>();

        services.AddScoped<ISpendingPeriodReader, SqlSpendingInsightsReadModel>();
        services.AddScoped<ISpendingInsightsReadModel, SqlSpendingInsightsReadModel>();

        services.AddScoped<IItemInsightsReadModel, SqlItemInsightsReadModel>();

        services.AddScoped<IVatInsightsReadModel, SqlVatInsightsReadModel>();

        services.AddScoped<IPlacesInsightsReadModel, SqlPlacesInsightsReadModel>();

        services.AddScoped<ISearchReadModel, SqlSearchReadModel>();

        services.AddScoped<ICategoryRepository, SqlCategoryRepository>();

        services.AddScoped<ICategoryRuleReadModel, SqlCategoryRuleReadModel>();

        services.AddScoped<IUserProfileStore, SqlUserProfileStore>();

        services.AddScoped<IBudgetRepository, SqlBudgetRepository>();

        services.AddScoped<IWarrantyRepository, SqlWarrantyRepository>();

        services.AddScoped<IOpenReturnsReadModel, SqlOpenReturnsReadModel>();

        services.AddScoped<IReceiptExportReadModel, SqlReceiptExportReadModel>();

        services.AddScoped<IExpiryReminderReadModel, SqlExpiryReminderReadModel>();

        services.AddScoped<IAuditLog, SqlAuditLog>();

        services.AddScoped<IUserQuotaUsageStore, SqlUserQuotaUsageStore>();

        services.AddScoped<IAdminReceiptReadModel, SqlAdminReceiptReadModel>();

        services.AddScoped<IAdminReceiptStore, SqlAdminReceiptStore>();

        services.AddScoped<IAdminProcessingAttemptReadModel, SqlAdminProcessingAttemptReadModel>();

        services.AddScoped<IAdminMerchantReadModel, SqlAdminMerchantReadModel>();

        services.AddScoped<IAdminMerchantStore, SqlAdminMerchantStore>();

        services.AddScoped<IAdminCategoryReadModel, SqlAdminCategoryReadModel>();
        services.AddScoped<IAdminCategoryStore, SqlAdminCategoryStore>();
        services.AddScoped<IAdminCategoryRuleReadModel, SqlAdminCategoryRuleReadModel>();
        services.AddScoped<IAdminCategoryRuleStore, SqlAdminCategoryRuleStore>();

        services.AddScoped<IAdminAuditReadModel, SqlAdminAuditReadModel>();

        services.AddScoped<IExpiredDataCleaner, SqlExpiredDataCleaner>();

        services.AddScoped<IUnitOfWork, KvittonUnitOfWork>();

        return services;
    }
}
