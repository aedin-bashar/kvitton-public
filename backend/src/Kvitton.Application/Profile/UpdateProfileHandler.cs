using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Geocoding;
using Kvitton.Application.Identity;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Profile;

internal sealed class UpdateProfileHandler
    : IRequestHandler<UpdateProfile, Result<ProfileView>>
{
    internal const string DefaultHomeCountry = "SE";

    private readonly IUserProfileStore _profiles;
    private readonly IIdentityService _identity;
    private readonly IGeocoder _geocoder;
    private readonly IClock _clock;

    public UpdateProfileHandler(
        IUserProfileStore profiles,
        IIdentityService identity,
        IGeocoder geocoder,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(geocoder);
        ArgumentNullException.ThrowIfNull(clock);

        _profiles = profiles;
        _identity = identity;
        _geocoder = geocoder;
        _clock = clock;
    }

    public async Task<Result<ProfileView>> HandleAsync(
        UpdateProfile request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var account = await _identity
            .GetAccountAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (account is null)
        {
            return ProfileErrors.AccountNotFound;
        }

        var current = await _profiles
            .GetOrCreateAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (current is null)
        {
            return ProfileErrors.AccountNotFound;
        }

        var displayName = Blank(request.DisplayName);
        var homeCity = Blank(request.HomeCity);

        var home = await ResolveHomeAsync(current, homeCity, cancellationToken).ConfigureAwait(false);

        var updated = current with
        {
            DisplayName = displayName,
            LanguageCode = request.LanguageCode.Trim().ToLowerInvariant(),
            CurrencyCode = request.CurrencyCode.Trim().ToUpperInvariant(),
            HomeCity = homeCity,
            HomeCountryCode = home.CountryCode,
            HomeLatitude = home.Latitude,
            HomeLongitude = home.Longitude,
            HomeGeocodedAtUtc = home.GeocodedAtUtc,
        };

        await _profiles
            .UpdateAsync(updated, _clock.UtcNow, cancellationToken)
            .ConfigureAwait(false);

        return ProfileMapper.ToView(updated, account.EmailVerified);
    }

    private async Task<HomeLocation> ResolveHomeAsync(
        StoredUserProfile current,
        string? newHomeCity,
        CancellationToken cancellationToken)
    {
        if (string.Equals(newHomeCity, current.HomeCity, StringComparison.Ordinal))
        {
            return new HomeLocation(
                current.HomeCountryCode,
                current.HomeLatitude,
                current.HomeLongitude,
                current.HomeGeocodedAtUtc);
        }

        if (newHomeCity is null)
        {
            return new HomeLocation(CountryCode: null, Latitude: null, Longitude: null, GeocodedAtUtc: null);
        }

        var country = CountryCode.From(DefaultHomeCountry);

        var placed = await _geocoder
            .GeocodeAsync(
                GeocodeQuery.Create(street: null, postalCode: null, city: newHomeCity, country),
                cancellationToken)
            .ConfigureAwait(false);

        return placed.IsSuccess
            ? new HomeLocation(country.Value, placed.Latitude, placed.Longitude, _clock.UtcNow)
            : new HomeLocation(country.Value, Latitude: null, Longitude: null, GeocodedAtUtc: null);
    }

    private static string? Blank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private readonly record struct HomeLocation(
        string? CountryCode,
        decimal? Latitude,
        decimal? Longitude,
        DateTimeOffset? GeocodedAtUtc);
}
