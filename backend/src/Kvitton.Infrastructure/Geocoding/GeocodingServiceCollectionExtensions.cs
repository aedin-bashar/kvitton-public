using Kvitton.Application.Geocoding;
using Kvitton.Infrastructure.Geocoding.Nominatim;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Geocoding;

public static class GeocodingServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonGeocoding(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<GeocodingOptions>()
            .Bind(configuration.GetSection(GeocodingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddHttpClient(
                nameof(NominatimGeocoder),
                (provider, client) =>
                {
                    var options = provider.GetRequiredService<IOptions<GeocodingOptions>>().Value;

                    client.BaseAddress = new Uri("https://nominatim.openstreetmap.org/");
                    client.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
                })
            .SetHandlerLifetime(TimeSpan.FromMinutes(5));

        services.AddSingleton<IGeocoder>(CreateGeocoder);

        return services;
    }

    private static IGeocoder CreateGeocoder(IServiceProvider services)
    {
        var provider = services.GetRequiredService<IOptions<GeocodingOptions>>().Value.Provider;

        return provider switch
        {
            GeocodingProvider.Nominatim => CreateNominatimGeocoder(services),
            _ => throw new InvalidOperationException(
                $"{GeocodingOptions.SectionName}:Provider is '{provider}', which no geocoder "
                + "implements."),
        };
    }

    private static NominatimGeocoder CreateNominatimGeocoder(IServiceProvider services) =>
        new(
            services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(NominatimGeocoder)),
            services.GetRequiredService<IOptions<GeocodingOptions>>(),
            services.GetRequiredService<TimeProvider>(),
            services.GetRequiredService<ILogger<NominatimGeocoder>>());
}
