using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Geocoding;
using Kvitton.Application.Identity;
using Kvitton.Application.Profile;
using Kvitton.Application.Tests.Merchants;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Profile;

public class UpdateProfileTests
{
    private static readonly Guid Owner = Guid.NewGuid();

    private static readonly DateTimeOffset Now = new(2026, 8, 28, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset EarlierGeocode = new(2026, 8, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Leaving_the_home_city_alone_does_not_call_the_geocoder()
    {
        var world = World.ForOwner(geocoder: StubGeocoder.Always(GeocodeResult.Success(1m, 2m)));
        world.Profiles.Seed(Stored() with
        {
            HomeCity = "Stockholm",
            HomeCountryCode = "SE",
            HomeLatitude = 59.329m,
            HomeLongitude = 18.068m,
            HomeGeocodedAtUtc = EarlierGeocode,
        });

        var result = await world.HandleAsync(homeCity: "Stockholm", displayName: "Ny Namn");

        Assert.True(result.IsSuccess);
        Assert.Empty(world.Geocoder.Requests);
        Assert.Equal(59.329m, world.Profiles.Row!.HomeLatitude);
        Assert.Equal(EarlierGeocode, world.Profiles.Row!.HomeGeocodedAtUtc);
        Assert.Equal("Ny Namn", world.Profiles.Row!.DisplayName);
        Assert.Equal(Now, world.Profiles.LastUpdatedAtUtc);
    }

    [Fact]
    public async Task A_changed_home_city_is_re_geocoded_and_stamped_now()
    {
        var world = World.ForOwner(geocoder: StubGeocoder.Always(GeocodeResult.Success(57.7089m, 11.9746m)));
        world.Profiles.Seed(Stored() with { HomeCity = "Stockholm", HomeCountryCode = "SE" });

        var result = await world.HandleAsync(homeCity: "  Göteborg ");

        Assert.Equal("Göteborg", result.Value.HomeCity);
        Assert.Equal("Göteborg", Assert.Single(world.Geocoder.Requests).City);
        Assert.Equal("SE", Assert.Single(world.Geocoder.Requests).Country!.Value);
        Assert.Equal(57.7089m, world.Profiles.Row!.HomeLatitude);
        Assert.Equal(11.9746m, world.Profiles.Row!.HomeLongitude);
        Assert.Equal("SE", world.Profiles.Row!.HomeCountryCode);
        Assert.Equal(Now, world.Profiles.Row!.HomeGeocodedAtUtc);
    }

    [Fact]
    public async Task A_city_the_geocoder_cannot_place_is_still_saved_without_coordinates()
    {
        var world = World.ForOwner(geocoder: StubGeocoder.Always(GeocodeResult.Failed("Nominatim down")));
        world.Profiles.Seed(Stored() with
        {
            HomeCity = "Stockholm",
            HomeLatitude = 59.329m,
            HomeLongitude = 18.068m,
            HomeGeocodedAtUtc = EarlierGeocode,
        });

        var result = await world.HandleAsync(homeCity: "Kiruna");

        Assert.True(result.IsSuccess);
        Assert.Equal("Kiruna", world.Profiles.Row!.HomeCity);
        Assert.Null(world.Profiles.Row!.HomeLatitude);
        Assert.Null(world.Profiles.Row!.HomeLongitude);
        Assert.Null(world.Profiles.Row!.HomeGeocodedAtUtc);
    }

    [Fact]
    public async Task Clearing_the_home_city_nulls_the_city_country_and_coordinates()
    {
        var world = World.ForOwner(geocoder: StubGeocoder.Always(GeocodeResult.Success(1m, 2m)));
        world.Profiles.Seed(Stored() with
        {
            HomeCity = "Stockholm",
            HomeCountryCode = "SE",
            HomeLatitude = 59.329m,
            HomeLongitude = 18.068m,
            HomeGeocodedAtUtc = EarlierGeocode,
        });

        var result = await world.HandleAsync(homeCity: "   ");

        Assert.Null(result.Value.HomeCity);
        Assert.Empty(world.Geocoder.Requests);
        Assert.Null(world.Profiles.Row!.HomeCity);
        Assert.Null(world.Profiles.Row!.HomeCountryCode);
        Assert.Null(world.Profiles.Row!.HomeLatitude);
        Assert.Null(world.Profiles.Row!.HomeLongitude);
        Assert.Null(world.Profiles.Row!.HomeGeocodedAtUtc);
    }

    [Fact]
    public async Task The_currency_is_stored_upper_case_and_the_language_lower_case()
    {
        var world = World.ForOwner(geocoder: StubGeocoder.Always(GeocodeResult.NotFound()));
        world.Profiles.Seed(Stored());

        var result = await world.HandleAsync(languageCode: "EN", currencyCode: "eur");

        Assert.Equal("en", result.Value.LanguageCode);
        Assert.Equal("EUR", result.Value.CurrencyCode);
        Assert.Equal("EUR", world.Profiles.Row!.CurrencyCode);
    }

    [Theory]
    [InlineData("de", "SEK")]
    [InlineData("sv", "kr")]
    [InlineData("sv", "")]
    public async Task A_body_that_is_not_a_whole_profile_is_validation_failed(string language, string currency)
    {
        var world = World.ForOwner(geocoder: StubGeocoder.Always(GeocodeResult.NotFound()));
        world.Profiles.Seed(Stored());

        var result = await world.HandleAsync(languageCode: language, currencyCode: currency);

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.Profiles.Writes);
    }

    [Fact]
    public async Task An_account_that_no_longer_exists_is_invalid_credentials()
    {
        var world = World.ForDeletedAccount(StubGeocoder.Always(GeocodeResult.NotFound()));
        world.Profiles.Seed(Stored());

        var result = await world.HandleAsync(homeCity: "Malmö");

        Assert.Equal(ProfileErrors.AccountNotFound, result.Error);
        Assert.Equal(0, world.Profiles.Writes);
    }

    [Fact]
    public async Task The_view_it_returns_reflects_the_saved_state_and_the_verified_flag()
    {
        var world = World.ForOwner(
            geocoder: StubGeocoder.Always(GeocodeResult.Success(1m, 2m)),
            emailVerified: true);
        world.Profiles.Seed(Stored());

        var result = await world.HandleAsync(homeCity: "Uppsala", displayName: "  ");

        Assert.Null(result.Value.DisplayName);
        Assert.True(result.Value.EmailVerified);
        Assert.Equal("Uppsala", result.Value.HomeCity);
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

        private World(IIdentityService identity, StubGeocoder geocoder)
        {
            Profiles = new FakeUserProfileStore();
            Geocoder = geocoder;

            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IUserProfileStore>(Profiles);
            services.AddSingleton<IIdentityService>(identity);
            services.AddSingleton<IGeocoder>(geocoder);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeUserProfileStore Profiles { get; }

        public StubGeocoder Geocoder { get; }

        public static World ForOwner(StubGeocoder geocoder, bool emailVerified = false) =>
            new(StubAccountLookup.Returning(Owner, "bo@example.com", emailVerified), geocoder);

        public static World ForDeletedAccount(StubGeocoder geocoder) =>
            new(StubAccountLookup.Empty(), geocoder);

        public Task<Result<ProfileView>> HandleAsync(
            string? displayName = null,
            string languageCode = "sv",
            string currencyCode = "SEK",
            string? homeCity = null,
            Guid? userId = null) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(
                    new UpdateProfile(userId ?? Owner, displayName, languageCode, currencyCode, homeCity),
                    default);
    }
}
