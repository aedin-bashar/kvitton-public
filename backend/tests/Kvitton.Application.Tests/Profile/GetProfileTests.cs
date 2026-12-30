using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Geocoding;
using Kvitton.Application.Identity;
using Kvitton.Application.Profile;
using Kvitton.Application.Tests.Merchants;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Profile;

public class GetProfileTests
{
    private static readonly Guid Owner = Guid.NewGuid();

    [Fact]
    public async Task It_answers_the_stored_fields_and_the_verified_flag_from_identity()
    {
        var world = World.ForOwner(emailVerified: true);
        world.Profiles.Seed(Stored() with
        {
            DisplayName = "Bo Andersson",
            LanguageCode = "en",
            CurrencyCode = "SEK",
            HomeCity = "Göteborg",
        });

        var result = await world.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal("Bo Andersson", result.Value.DisplayName);
        Assert.True(result.Value.EmailVerified);
        Assert.Equal("en", result.Value.LanguageCode);
        Assert.Equal("SEK", result.Value.CurrencyCode);
        Assert.Equal("Göteborg", result.Value.HomeCity);
    }

    [Fact]
    public async Task An_empty_display_name_reads_as_null()
    {
        var world = World.ForOwner(emailVerified: false);
        world.Profiles.Seed(Stored() with { DisplayName = "" });

        var result = await world.HandleAsync();

        Assert.Null(result.Value.DisplayName);
        Assert.False(result.Value.EmailVerified);
    }

    [Fact]
    public async Task An_account_that_no_longer_exists_is_invalid_credentials()
    {
        var world = World.ForDeletedAccount();
        world.Profiles.Seed(Stored());

        var result = await world.HandleAsync();

        Assert.True(result.IsFailure);
        Assert.Equal(ProfileErrors.AccountNotFound, result.Error);
    }

    [Fact]
    public async Task A_signed_in_caller_with_no_profile_gets_a_default_profile()
    {
        var world = World.ForOwner(emailVerified: true);

        var result = await world.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(Owner, world.Profiles.Row!.UserId);
        Assert.Equal("sv", result.Value.LanguageCode);
        Assert.Equal("SEK", result.Value.CurrencyCode);
        Assert.True(result.Value.EmailVerified);
        Assert.Null(result.Value.DisplayName);
        Assert.Null(result.Value.HomeCity);
    }

    [Fact]
    public async Task A_caller_with_no_identity_is_refused()
    {
        var world = World.ForOwner(emailVerified: true);
        world.Profiles.Seed(Stored());

        var result = await world.HandleAsync(userId: Guid.Empty);

        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task The_token_reaches_the_store()
    {
        using var cancellation = new CancellationTokenSource();
        var world = World.ForOwner(emailVerified: true);
        world.Profiles.Seed(Stored());

        await world.HandleAsync(cancellation.Token);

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

        private World(IIdentityService identity)
        {
            Profiles = new FakeUserProfileStore();

            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IUserProfileStore>(Profiles);
            services.AddSingleton<IIdentityService>(identity);
            services.AddSingleton<IGeocoder>(StubGeocoder.Always(GeocodeResult.NotFound()));
            services.AddSingleton<IClock>(new FakeClock(new DateTimeOffset(2026, 8, 28, 12, 0, 0, TimeSpan.Zero)));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeUserProfileStore Profiles { get; }

        public static World ForOwner(bool emailVerified) =>
            new(StubAccountLookup.Returning(Owner, "bo@example.com", emailVerified));

        public static World ForDeletedAccount() => new(StubAccountLookup.Empty());

        public Task<Result<ProfileView>> HandleAsync(
            CancellationToken cancellationToken = default,
            Guid? userId = null) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new GetProfile(userId ?? Owner), cancellationToken);
    }
}
