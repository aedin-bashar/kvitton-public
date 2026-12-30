using Kvitton.Application.Profile;

namespace Kvitton.Application.Insights;

internal sealed class HomeLocationReader : IHomeLocationReader
{
    private readonly IUserProfileStore _profiles;

    public HomeLocationReader(IUserProfileStore profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);

        _profiles = profiles;
    }

    public async Task<HomeLocationLookup> FindAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var profile = await _profiles
            .FindAsync(userId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw MissingProfile.For(userId);

        if (profile.HomeCity is not { } city)
        {
            return HomeLocationLookup.NotSet;
        }

        if (profile is { HomeLatitude: { } latitude, HomeLongitude: { } longitude })
        {
            var country = profile.HomeCountryCode ?? UpdateProfileHandler.DefaultHomeCountry;

            return HomeLocationLookup.Available(
                new HomeLocation(city, country, latitude, longitude));
        }

        return HomeLocationLookup.NotYetLocated(city);
    }
}
