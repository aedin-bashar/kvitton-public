using Microsoft.AspNetCore.HttpOverrides;

namespace Kvitton.Api.Hosting;

public static class ReverseProxyServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonReverseProxy(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<ReverseProxyOptions>()
            .Bind(configuration.GetSection(ReverseProxyOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var settings = configuration
            .GetSection(ReverseProxyOptions.SectionName)
            .Get<ReverseProxyOptions>() ?? new ReverseProxyOptions();

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();

            foreach (var proxy in settings.ParsedProxies())
            {
                options.KnownProxies.Add(proxy);
            }

            options.ForwardedHeaders = options.KnownProxies.Count == 0

                ? ForwardedHeaders.None

                : ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

            options.ForwardLimit = 1;
        });

        return services;
    }
}
