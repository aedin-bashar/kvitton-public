using Kvitton.Application.Geocoding;
using Kvitton.Application.Identity;
using Kvitton.Application.Insights;
using Kvitton.Application.Profile;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Application.Tests.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Insights;

public class HomeLocationReaderTests
{
    private static readonly Guid Owner = Guid.NewGuid();

    [Fact]
    public async Task A_geocoded_home_city_is_available_with_its_point()
    {
        var world = new World();
        world.Profiles.Seed(Stored() with
        {
            HomeCity = "Göteborg",
            HomeCountryCode = "SE",
            HomeLatitude = 57.7089m,
            HomeLongitude = 11.9746m,
            HomeGeocodedAtUtc = new DateTimeOffset(2026, 8, 28, 12, 0, 0, TimeSpan.Zero),
        });

        var lookup = await world.FindAsync();

        Assert.True(lookup.IsAvailable);
        Assert.Equal(HomeCityAvailability.Available, lookup.Availability);
        Assert.Equal(new HomeLocation("Göteborg", "SE", 57.7089m, 11.9746m), lookup.Location);
    }

    [Fact]
    public async Task No_home_city_degrades_to_not_set()
    {
        var world = new World();
        world.Profiles.Seed(Stored());

        var lookup = await world.FindAsync();

        Assert.False(lookup.IsAvailable);
        Assert.Equal(HomeCityAvailability.NotSet, lookup.Availability);
        Assert.Null(lookup.Location);
        Assert.Null(lookup.UnlocatedCity);
    }

    [Fact]
    public async Task A_home_city_the_geocoder_never_placed_degrades_to_not_yet_located()
    {
        var world = new World();
        world.Profiles.Seed(Stored() with { HomeCity = "Kiruna", HomeCountryCode = "SE" });

        var lookup = await world.FindAsync();

        Assert.False(lookup.IsAvailable);
        Assert.Equal(HomeCityAvailability.NotYetLocated, lookup.Availability);
        Assert.Equal("Kiruna", lookup.UnlocatedCity);
    }

    [Fact]
    public async Task A_null_country_falls_back_to_Sweden_rather_than_failing()
    {
        var world = new World();
        world.Profiles.Seed(Stored() with
        {
            HomeCity = "Malmö",
            HomeCountryCode = null,
            HomeLatitude = 55.6050m,
            HomeLongitude = 13.0038m,
        });

        var lookup = await world.FindAsync();

        Assert.Equal("SE", lookup.Location!.CountryCode);
    }

    [Fact]
    public async Task A_signed_in_caller_with_no_profile_row_is_a_fault()
    {
        var world = new World();

        await Assert.ThrowsAsync<InvalidOperationException>(() => world.FindAsync());
    }

    [Fact]
    public async Task The_token_reaches_the_store()
    {
        using var cancellation = new CancellationTokenSource();
        var world = new World();
        world.Profiles.Seed(Stored());

        await world.FindAsync(cancellation.Token);

        Assert.Equal(cancellation.Token, world.Profiles.LastToken);
    }

    private static StoredUserProfile Stored() => new(
        Owner,
        DisplayName: "",
        LanguageCode: "sv",
        CurrencyCode: "SEK",
        HomeCity: null,
        HomeCountryCode: null,
        HomeLatitude: null,
        HomeLongitude: null,
        HomeGeocodedAtUtc: null);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            Profiles = new FakeUserProfileStore();

            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IUserProfileStore>(Profiles);
            services.AddSingleton<IIdentityService>(
                StubAccountLookup.Returning(Owner, "bo@example.com", emailVerified: true));
            services.AddSingleton<IGeocoder>(StubGeocoder.Always(GeocodeResult.NotFound()));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeUserProfileStore Profiles { get; }

        public Task<HomeLocationLookup> FindAsync(CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IHomeLocationReader>()
                .FindAsync(Owner, cancellationToken);
    }
}
