using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Merchants;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Quotas;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class PersistenceRegistrationTests
{
    private static IConfiguration Configuration(string? connectionString) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Kvitton"] = connectionString,
            })
            .Build();

    [Fact]
    public void A_missing_connection_string_fails_immediately()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AddKvittonPersistence(Configuration(connectionString: null)));

        Assert.Contains("ConnectionStrings:Kvitton", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_blank_connection_string_counts_as_missing()
    {
        Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AddKvittonPersistence(Configuration("   ")));
    }

    [Fact]
    public void The_context_resolves_from_the_container()
    {
        var services = new ServiceCollection()
            .AddKvittonPersistence(Configuration("Server=.;Database=Kvitton;Trusted_Connection=True;"))
            .BuildServiceProvider();

        using var scope = services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<KvittonDbContext>());
    }

    [Fact]
    public void The_image_store_resolves_and_shares_the_context_it_stages_into()
    {
        var services = new ServiceCollection()
            .AddKvittonPersistence(Configuration("Server=.;Database=Kvitton;Trusted_Connection=True;"))
            .BuildServiceProvider();

        using var scope = services.CreateScope();

        var store = scope.ServiceProvider.GetRequiredService<IReceiptImageStore>();

        Assert.IsType<SqlReceiptImageStore>(store);
        Assert.Same(store, scope.ServiceProvider.GetRequiredService<IReceiptImageStore>());

        using var other = services.CreateScope();
        Assert.NotSame(store, other.ServiceProvider.GetRequiredService<IReceiptImageStore>());
    }

    [Fact]
    public void The_audit_log_resolves_and_shares_the_context_it_stages_into()
    {
        var services = new ServiceCollection()
            .AddKvittonPersistence(Configuration("Server=.;Database=Kvitton;Trusted_Connection=True;"))
            .BuildServiceProvider();

        using var scope = services.CreateScope();

        var log = scope.ServiceProvider.GetRequiredService<IAuditLog>();

        Assert.IsType<SqlAuditLog>(log);
        Assert.Same(log, scope.ServiceProvider.GetRequiredService<IAuditLog>());

        using var other = services.CreateScope();
        Assert.NotSame(log, other.ServiceProvider.GetRequiredService<IAuditLog>());
    }

    [Fact]
    public void The_user_quota_usage_store_resolves_and_shares_the_context_it_stages_into()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddKvittonPersistence(Configuration("Server=.;Database=Kvitton;Trusted_Connection=True;"))
            .BuildServiceProvider();

        using var scope = services.CreateScope();

        var store = scope.ServiceProvider.GetRequiredService<IUserQuotaUsageStore>();

        Assert.IsType<SqlUserQuotaUsageStore>(store);
        Assert.Same(store, scope.ServiceProvider.GetRequiredService<IUserQuotaUsageStore>());

        using var other = services.CreateScope();
        Assert.NotSame(store, other.ServiceProvider.GetRequiredService<IUserQuotaUsageStore>());
    }

    [Fact]
    public void The_admin_receipt_read_model_and_store_resolve_and_share_the_request_context()
    {
        var services = new ServiceCollection()
            .AddKvittonPersistence(Configuration("Server=.;Database=Kvitton;Trusted_Connection=True;"))
            .BuildServiceProvider();

        using var scope = services.CreateScope();

        var readModel = scope.ServiceProvider.GetRequiredService<IAdminReceiptReadModel>();
        var store = scope.ServiceProvider.GetRequiredService<IAdminReceiptStore>();

        Assert.IsType<SqlAdminReceiptReadModel>(readModel);
        Assert.IsType<SqlAdminReceiptStore>(store);
        Assert.Same(readModel, scope.ServiceProvider.GetRequiredService<IAdminReceiptReadModel>());
        Assert.Same(store, scope.ServiceProvider.GetRequiredService<IAdminReceiptStore>());

        using var other = services.CreateScope();
        Assert.NotSame(store, other.ServiceProvider.GetRequiredService<IAdminReceiptStore>());
    }

    [Fact]
    public void The_admin_processing_attempt_read_model_resolves_and_shares_the_request_context()
    {
        var services = new ServiceCollection()
            .AddKvittonPersistence(Configuration("Server=.;Database=Kvitton;Trusted_Connection=True;"))
            .BuildServiceProvider();

        using var scope = services.CreateScope();

        var readModel = scope.ServiceProvider.GetRequiredService<IAdminProcessingAttemptReadModel>();

        Assert.IsType<SqlAdminProcessingAttemptReadModel>(readModel);
        Assert.Same(readModel, scope.ServiceProvider.GetRequiredService<IAdminProcessingAttemptReadModel>());

        using var other = services.CreateScope();
        Assert.NotSame(
            readModel,
            other.ServiceProvider.GetRequiredService<IAdminProcessingAttemptReadModel>());
    }

    [Fact]
    public void The_admin_merchant_read_model_and_store_resolve_and_share_the_request_context()
    {
        var services = new ServiceCollection()
            .AddKvittonPersistence(Configuration("Server=.;Database=Kvitton;Trusted_Connection=True;"))
            .BuildServiceProvider();

        using var scope = services.CreateScope();

        var readModel = scope.ServiceProvider.GetRequiredService<IAdminMerchantReadModel>();
        var store = scope.ServiceProvider.GetRequiredService<IAdminMerchantStore>();

        Assert.IsType<SqlAdminMerchantReadModel>(readModel);
        Assert.IsType<SqlAdminMerchantStore>(store);
        Assert.Same(readModel, scope.ServiceProvider.GetRequiredService<IAdminMerchantReadModel>());
        Assert.Same(store, scope.ServiceProvider.GetRequiredService<IAdminMerchantStore>());

        using var other = services.CreateScope();
        Assert.NotSame(store, other.ServiceProvider.GetRequiredService<IAdminMerchantStore>());
    }

    [Fact]
    public void The_admin_category_and_rule_read_models_and_stores_resolve_and_share_the_request_context()
    {
        var services = new ServiceCollection()
            .AddKvittonPersistence(Configuration("Server=.;Database=Kvitton;Trusted_Connection=True;"))
            .BuildServiceProvider();

        using var scope = services.CreateScope();

        var categoryReadModel = scope.ServiceProvider.GetRequiredService<IAdminCategoryReadModel>();
        var categoryStore = scope.ServiceProvider.GetRequiredService<IAdminCategoryStore>();
        var ruleReadModel = scope.ServiceProvider.GetRequiredService<IAdminCategoryRuleReadModel>();
        var ruleStore = scope.ServiceProvider.GetRequiredService<IAdminCategoryRuleStore>();

        Assert.IsType<SqlAdminCategoryReadModel>(categoryReadModel);
        Assert.IsType<SqlAdminCategoryStore>(categoryStore);
        Assert.IsType<SqlAdminCategoryRuleReadModel>(ruleReadModel);
        Assert.IsType<SqlAdminCategoryRuleStore>(ruleStore);

        using var other = services.CreateScope();
        Assert.NotSame(categoryStore, other.ServiceProvider.GetRequiredService<IAdminCategoryStore>());
        Assert.NotSame(ruleStore, other.ServiceProvider.GetRequiredService<IAdminCategoryRuleStore>());
    }

    [Fact]
    public void The_repository_the_store_and_the_unit_of_work_share_one_context_per_request()
    {
        var services = new ServiceCollection()
            .AddKvittonPersistence(Configuration("Server=.;Database=Kvitton;Trusted_Connection=True;"))
            .BuildServiceProvider();

        using var scope = services.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<KvittonDbContext>();

        var repository = Assert.IsType<SqlReceiptRepository>(
            scope.ServiceProvider.GetRequiredService<IReceiptRepository>());
        var store = Assert.IsType<SqlReceiptImageStore>(
            scope.ServiceProvider.GetRequiredService<IReceiptImageStore>());
        var flags = Assert.IsType<SqlReceiptDuplicateFlagStore>(
            scope.ServiceProvider.GetRequiredService<IReceiptDuplicateFlagStore>());
        var attempts = Assert.IsType<SqlReceiptProcessingAttemptStore>(
            scope.ServiceProvider.GetRequiredService<IReceiptProcessingAttemptStore>());
        var merchants = Assert.IsType<SqlMerchantRepository>(
            scope.ServiceProvider.GetRequiredService<IMerchantRepository>());
        var categoryRules = Assert.IsType<SqlCategoryRuleRepository>(
            scope.ServiceProvider.GetRequiredService<ICategoryRuleRepository>());
        var categories = Assert.IsType<SqlCategoryRepository>(
            scope.ServiceProvider.GetRequiredService<ICategoryRepository>());
        var merchantInsights = Assert.IsType<SqlMerchantInsightsReadModel>(
            scope.ServiceProvider.GetRequiredService<IMerchantInsightsReadModel>());
        var unitOfWork = Assert.IsType<KvittonUnitOfWork>(
            scope.ServiceProvider.GetRequiredService<IUnitOfWork>());

        Assert.Same(repository, scope.ServiceProvider.GetRequiredService<IReceiptRepository>());
        Assert.Same(merchants, scope.ServiceProvider.GetRequiredService<IMerchantRepository>());
        Assert.Same(store, scope.ServiceProvider.GetRequiredService<IReceiptImageStore>());
        Assert.Same(flags, scope.ServiceProvider.GetRequiredService<IReceiptDuplicateFlagStore>());
        Assert.Same(
            attempts,
            scope.ServiceProvider.GetRequiredService<IReceiptProcessingAttemptStore>());
        Assert.Same(categoryRules, scope.ServiceProvider.GetRequiredService<ICategoryRuleRepository>());
        Assert.Same(categories, scope.ServiceProvider.GetRequiredService<ICategoryRepository>());
        Assert.Same(
            merchantInsights,
            scope.ServiceProvider.GetRequiredService<IMerchantInsightsReadModel>());
        Assert.Same(unitOfWork, scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        Assert.Same(context, scope.ServiceProvider.GetRequiredService<KvittonDbContext>());

        var learnedRules = Assert.IsType<SqlCategoryRuleReadModel>(
            scope.ServiceProvider.GetRequiredService<ICategoryRuleReadModel>());
        Assert.Same(learnedRules, scope.ServiceProvider.GetRequiredService<ICategoryRuleReadModel>());

        using var other = services.CreateScope();

        Assert.NotSame(
            learnedRules,
            other.ServiceProvider.GetRequiredService<ICategoryRuleReadModel>());
        Assert.NotSame(repository, other.ServiceProvider.GetRequiredService<IReceiptRepository>());
        Assert.NotSame(merchants, other.ServiceProvider.GetRequiredService<IMerchantRepository>());
        Assert.NotSame(flags, other.ServiceProvider.GetRequiredService<IReceiptDuplicateFlagStore>());
        Assert.NotSame(
            attempts,
            other.ServiceProvider.GetRequiredService<IReceiptProcessingAttemptStore>());
        Assert.NotSame(
            categoryRules,
            other.ServiceProvider.GetRequiredService<ICategoryRuleRepository>());
        Assert.NotSame(categories, other.ServiceProvider.GetRequiredService<ICategoryRepository>());
        Assert.NotSame(
            merchantInsights,
            other.ServiceProvider.GetRequiredService<IMerchantInsightsReadModel>());
        Assert.NotSame(unitOfWork, other.ServiceProvider.GetRequiredService<IUnitOfWork>());
    }
}
