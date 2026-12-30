using Kvitton.Application.Geocoding;
using Kvitton.Infrastructure.Geocoding;
using Kvitton.Infrastructure.Geocoding.Nominatim;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Geocoding;

public class GeocodingRegistrationTests
{
    [Fact]
    public void Nominatim_is_what_answers_by_default()
    {
        using var services = Build();

        Assert.Equal(GeocodingProvider.Nominatim, Options(services).Provider);
        Assert.IsType<NominatimGeocoder>(services.GetRequiredService<IGeocoder>());
    }

    [Fact]
    public void One_geocoder_serves_every_scope()
    {
        using var services = Build();
        using var scope = services.CreateScope();
        using var other = services.CreateScope();

        Assert.Same(
            scope.ServiceProvider.GetRequiredService<IGeocoder>(),
            other.ServiceProvider.GetRequiredService<IGeocoder>());
    }

    [Fact]
    public void The_section_defaults_to_the_specifications_own_values()
    {
        var options = Options(Build());

        Assert.Equal(
            "Kvitton/1.0 (+https://github.com/aedin-bashar/kvitton-public)",
            options.UserAgent);
        Assert.Equal(1.0, options.RequestsPerSecond);
        Assert.True(options.Enabled);
    }

    [Fact]
    public void The_configured_user_agent_travels_with_the_client()
    {
        using var services = Build(new Dictionary<string, string?>
        {
            ["Geocoding:UserAgent"] = "MyTestApp/1.0 (contact@example.test)",
        });

        var client = services
            .GetRequiredService<IHttpClientFactory>()
            .CreateClient(nameof(NominatimGeocoder));

        Assert.Equal(
            "MyTestApp/1.0 (contact@example.test)",
            client.DefaultRequestHeaders.UserAgent.ToString());
    }

    [Theory]
    [InlineData("1.01")]
    [InlineData("2")]
    public void A_rate_above_the_policys_ceiling_is_refused(string requestsPerSecond)
    {
        Assert.Throws<OptionsValidationException>(() => Options(Build(new Dictionary<string, string?>
        {
            ["Geocoding:RequestsPerSecond"] = requestsPerSecond,
        })));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void A_rate_that_is_zero_or_negative_is_refused(string requestsPerSecond)
    {
        Assert.Throws<OptionsValidationException>(() => Options(Build(new Dictionary<string, string?>
        {
            ["Geocoding:RequestsPerSecond"] = requestsPerSecond,
        })));
    }

    [Fact]
    public void A_blank_user_agent_is_refused()
    {
        Assert.Throws<OptionsValidationException>(() => Options(Build(new Dictionary<string, string?>
        {
            ["Geocoding:UserAgent"] = "",
        })));
    }

    [Fact]
    public void An_unknown_provider_name_stops_the_host()
    {
        Assert.Throws<InvalidOperationException>(() => Options(Build(new Dictionary<string, string?>
        {
            ["Geocoding:Provider"] = "GoogleMaps",
        })));
    }

    [Fact]
    public void An_unknown_provider_number_stops_the_host()
    {
        Assert.Throws<OptionsValidationException>(() => Options(Build(new Dictionary<string, string?>
        {
            ["Geocoding:Provider"] = "7",
        })));
    }

    private static ServiceProvider Build(Dictionary<string, string?>? settings = null) =>
        new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddKvittonGeocoding(
                new ConfigurationBuilder()
                    .AddInMemoryCollection(settings ?? [])
                    .Build())
            .BuildServiceProvider();

    private static GeocodingOptions Options(ServiceProvider services) =>
        services.GetRequiredService<IOptions<GeocodingOptions>>().Value;
}
