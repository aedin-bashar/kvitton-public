using Kvitton.Application;
using Kvitton.Application.Admin;
using Kvitton.Application.Quotas;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.ReceiptAnalysis;
using Kvitton.Infrastructure.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Quotas;

public class QuotaRegistrationTests
{
    private const string ConnectionString = "Server=.;Database=Kvitton;Trusted_Connection=True;";

    [Fact]
    public void The_two_ceilings_default_to_the_free_tier()
    {
        var options = Resolve(Configuration());

        Assert.Equal(500, options.MonthlyPageLimit);
        Assert.Equal(25, options.DefaultUserMonthlyPages);
    }

    [Fact]
    public void Both_ceilings_are_read_from_configuration()
    {
        var options = Resolve(Configuration(new Dictionary<string, string?>
        {
            ["ReceiptAnalysisQuota:MonthlyPageLimit"] = "300",
            ["ReceiptAnalysisQuota:DefaultUserMonthlyPages"] = "10",
        }));

        Assert.Equal(300, options.MonthlyPageLimit);
        Assert.Equal(10, options.DefaultUserMonthlyPages);
    }

    [Fact]
    public void The_retry_cadence_defaults_to_the_specifications_and_is_read_from_configuration()
    {
        Assert.Equal(15, Resolve(Configuration()).RetryCheckIntervalMinutes);

        var configured = Resolve(Configuration(new Dictionary<string, string?>
        {
            ["ReceiptAnalysisQuota:RetryCheckIntervalMinutes"] = "5",
        }));

        Assert.Equal(5, configured.RetryCheckIntervalMinutes);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1441")]
    public void A_retry_cadence_outside_the_allowed_range_stops_the_deployment(string minutes) =>
        Assert.Throws<OptionsValidationException>(
            () => Resolve(Configuration(new Dictionary<string, string?>
            {
                ["ReceiptAnalysisQuota:RetryCheckIntervalMinutes"] = minutes,
            })));

    [Theory]
    [InlineData("501")]
    [InlineData("1000")]
    [InlineData("0")]
    [InlineData("-1")]
    public void A_monthly_limit_outside_the_free_tier_stops_the_deployment(string limit) =>
        Assert.Throws<OptionsValidationException>(
            () => Resolve(Configuration(new Dictionary<string, string?>
            {
                ["ReceiptAnalysisQuota:MonthlyPageLimit"] = limit,
            })));

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("501")]
    public void A_per_user_default_outside_the_free_tier_stops_the_deployment(string pages) =>
        Assert.Throws<OptionsValidationException>(
            () => Resolve(Configuration(new Dictionary<string, string?>
            {
                ["ReceiptAnalysisQuota:DefaultUserMonthlyPages"] = pages,
            })));

    [Fact]
    public void A_per_user_default_above_the_global_limit_is_allowed()
    {
        var options = Resolve(Configuration(new Dictionary<string, string?>
        {
            ["ReceiptAnalysisQuota:MonthlyPageLimit"] = "100",
            ["ReceiptAnalysisQuota:DefaultUserMonthlyPages"] = "200",
        }));

        Assert.Equal(200, options.DefaultUserMonthlyPages);
    }

    [Fact]
    public void The_reservation_resolves_scoped_over_the_request_context()
    {
        var services = Build(Configuration());

        using var scope = services.CreateScope();

        var reservation = scope.ServiceProvider.GetRequiredService<IQuotaReservationService>();

        Assert.IsType<SqlQuotaReservationService>(reservation);
        Assert.Same(reservation, scope.ServiceProvider.GetRequiredService<IQuotaReservationService>());

        using var other = services.CreateScope();

        Assert.NotSame(reservation, other.ServiceProvider.GetRequiredService<IQuotaReservationService>());
    }

    [Fact]
    public void The_renewal_check_resolves_scoped_over_the_request_context()
    {
        var services = Build(Configuration());

        using var scope = services.CreateScope();

        var renewal = scope.ServiceProvider.GetRequiredService<IQuotaPeriodRenewalService>();

        Assert.IsType<SqlQuotaPeriodRenewalService>(renewal);
        Assert.Same(renewal, scope.ServiceProvider.GetRequiredService<IQuotaPeriodRenewalService>());

        using var other = services.CreateScope();

        Assert.NotSame(renewal, other.ServiceProvider.GetRequiredService<IQuotaPeriodRenewalService>());
    }

    [Fact]
    public void The_month_close_resolves_scoped_over_the_request_context()
    {
        var services = Build(Configuration());

        using var scope = services.CreateScope();

        var exhaustion = scope.ServiceProvider.GetRequiredService<IQuotaPeriodExhaustionService>();

        Assert.IsType<SqlQuotaPeriodExhaustionService>(exhaustion);
        Assert.Same(exhaustion, scope.ServiceProvider.GetRequiredService<IQuotaPeriodExhaustionService>());

        using var other = services.CreateScope();

        Assert.NotSame(
            exhaustion,
            other.ServiceProvider.GetRequiredService<IQuotaPeriodExhaustionService>());
    }

    [Fact]
    public void The_admin_dashboard_read_model_resolves_scoped_over_the_request_context()
    {
        var services = Build(Configuration());

        using var scope = services.CreateScope();

        var readModel = scope.ServiceProvider.GetRequiredService<IAdminDashboardReadModel>();

        Assert.IsType<SqlAdminDashboardReadModel>(readModel);
        Assert.Same(readModel, scope.ServiceProvider.GetRequiredService<IAdminDashboardReadModel>());

        var context = scope.ServiceProvider.GetRequiredService<KvittonDbContext>();
        Assert.Same(context, scope.ServiceProvider.GetRequiredService<KvittonDbContext>());

        using var other = scope.ServiceProvider.CreateScope();

        Assert.NotSame(readModel, other.ServiceProvider.GetRequiredService<IAdminDashboardReadModel>());
    }

    [Fact]
    public void The_admin_user_read_model_resolves_scoped_over_the_request_context()
    {
        var services = Build(Configuration());

        using var scope = services.CreateScope();

        var readModel = scope.ServiceProvider.GetRequiredService<IAdminUserReadModel>();

        Assert.IsType<SqlAdminUserReadModel>(readModel);
        Assert.Same(readModel, scope.ServiceProvider.GetRequiredService<IAdminUserReadModel>());

        using var other = scope.ServiceProvider.CreateScope();

        Assert.NotSame(readModel, other.ServiceProvider.GetRequiredService<IAdminUserReadModel>());
    }

    [Fact]
    public void The_admin_settings_store_resolves_scoped_over_the_request_context()
    {
        var services = Build(Configuration());

        using var scope = services.CreateScope();

        var store = scope.ServiceProvider.GetRequiredService<IAdminSettingsStore>();

        Assert.IsType<SqlAdminSettingsStore>(store);
        Assert.Same(store, scope.ServiceProvider.GetRequiredService<IAdminSettingsStore>());

        using var other = scope.ServiceProvider.CreateScope();

        Assert.NotSame(store, other.ServiceProvider.GetRequiredService<IAdminSettingsStore>());
    }

    [Fact]
    public void It_resolves_the_one_owner_of_quota_date_arithmetic()
    {
        var services = Build(Configuration());

        using var scope = services.CreateScope();

        Assert.IsType<CalendarMonthQuotaPeriodCalculator>(
            scope.ServiceProvider.GetRequiredService<IQuotaPeriodCalculator>());
    }

    [Theory]
    [InlineData("Fake", true)]
    [InlineData("AzureDocumentIntelligence", true)]
    [InlineData("DocumentAI", false)]
    public void Page_limits_apply_only_while_a_page_costs_something(string provider, bool enforced)
    {
        var configuration = Configuration(new Dictionary<string, string?>
        {
            ["ReceiptAnalysis:Provider"] = provider,
        });

        using var services = new ServiceCollection()
            .AddKvittonQuotas(configuration)
            .Configure<ReceiptAnalysisOptions>(configuration.GetSection(ReceiptAnalysisOptions.SectionName))
            .BuildServiceProvider();

        Assert.Equal(
            enforced,
            services.GetRequiredService<IOptions<ReceiptAnalysisQuotaOptions>>().Value.EnforceLimits);
    }

    private static IConfiguration Configuration(Dictionary<string, string?>? values = null) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values ?? [])
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Kvitton"] = ConnectionString,
            })
            .Build();

    private static ServiceProvider Build(IConfiguration configuration) =>
        new ServiceCollection()
            .AddLogging()
            .AddKvittonApplication()
            .AddKvittonPersistence(configuration)
            .AddKvittonTime()
            .AddKvittonQuotas(configuration)
            .BuildServiceProvider();

    private static ReceiptAnalysisQuotaOptions Resolve(IConfiguration configuration)
    {
        var services = new ServiceCollection()
            .AddKvittonQuotas(configuration)
            .BuildServiceProvider();

        return services.GetRequiredService<IOptions<ReceiptAnalysisQuotaOptions>>().Value;
    }
}
