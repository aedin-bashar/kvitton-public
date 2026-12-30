using Kvitton.Api.Diagnostics;
using Kvitton.Api.Endpoints;
using Kvitton.Api.RateLimiting;
using Kvitton.Application;
using Kvitton.Infrastructure.BackgroundProcessing;
using Kvitton.Infrastructure.Email;
using Kvitton.Infrastructure.Geocoding;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Imaging;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.ReceiptAnalysis;
using Kvitton.Infrastructure.Time;

namespace Kvitton.Api.Hosting;

public static class KvittonApiComposition
{
    public static IServiceCollection AddKvittonApi(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddKvittonApplication();

        services.AddKvittonPersistence(configuration);

        services.AddKvittonImaging(configuration);

        services.AddKvittonTime();

        services.AddKvittonGeocoding(configuration);

        services.AddKvittonQuotas(configuration);

        services.AddKvittonReceiptAnalysis(configuration);

        services.AddKvittonBackgroundProcessing(configuration);

        services.AddKvittonEmail(configuration);

        services.AddKvittonIdentity(configuration);

        services.AddKvittonJwt(configuration);

        services.AddKvittonRefreshTokens(configuration);

        services.AddKvittonReverseProxy(configuration);

        services.AddKvittonRateLimiting(configuration);

        services.AddKvittonProblemDetails();

        services.Configure<RouteOptions>(options =>
            options.ConstraintMap[SpaFallbackConstraint.Name] = typeof(SpaFallbackConstraint));

        return services;
    }

    public static WebApplication UseKvittonApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseKvittonCorrelationId();

        app.UseExceptionHandler();

        app.UseForwardedHeaders();

        app.UseKvittonSecurityHeaders();

        app.UseKvittonApiStatusCodeProblems();

        app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = StaticAssetCaching.SetCacheControl });

        app.UseAuthentication();
        app.UseAuthorization();

        app.UseRateLimiter();

        app.MapAuthEndpoints();

        app.MapReceiptEndpoints();


        app.MapCategoryEndpoints();

        app.MapCategoryRuleEndpoints();

        app.MapInsightsEndpoints();

        app.MapProfileEndpoints();

        app.MapBudgetEndpoints();

        app.MapWarrantyEndpoints();

        app.MapReturnsEndpoints();

        app.MapExportEndpoints();

        app.MapDataExportEndpoints();

        app.MapAccountEndpoints();

        app.MapSearchEndpoints();

        var admin = app.MapAdminEndpoints();

        admin.MapAdminDashboardEndpoint();

        admin.MapAdminUserEndpoints();

        admin.MapAdminQuotaEndpoint();

        admin.MapAdminReceiptEndpoints();

        admin.MapAdminProcessingAttemptEndpoints();

        admin.MapAdminMerchantEndpoints();

        admin.MapAdminCategoryEndpoints();
        admin.MapAdminCategoryRuleEndpoints();

        admin.MapAdminHealthEndpoint();

        admin.MapAdminSettingsEndpoints();

        admin.MapAdminEmailEndpoints();

        admin.MapAdminAuditEndpoint();

        app.MapFallbackToFile(
            $"{{**path:nonfile:{SpaFallbackConstraint.Name}}}",
            "index.html",
            new StaticFileOptions { OnPrepareResponse = StaticAssetCaching.SetCacheControl });

        return app;
    }
}
