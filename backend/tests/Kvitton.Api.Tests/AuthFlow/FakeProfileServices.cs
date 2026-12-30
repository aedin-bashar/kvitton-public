using Kvitton.Application.Geocoding;
using Kvitton.Application.Profile;

namespace Kvitton.Api.Tests.AuthFlow;

internal sealed class FakeUserProfileStore : IUserProfileStore
{
    private StoredUserProfile? _row;

    public StoredUserProfile? Row => _row;

    public int Writes { get; private set; }

    public DateTimeOffset? LastUpdatedAtUtc { get; private set; }

    public FakeUserProfileStore Seed(StoredUserProfile row)
    {
        _row = row;

        return this;
    }

    public FakeUserProfileStore SeedFor(Guid userId) =>
        Seed(new StoredUserProfile(
            userId,
            DisplayName: string.Empty,
            LanguageCode: "sv",
            CurrencyCode: "SEK",
            HomeCity: null,
            HomeCountryCode: null,
            HomeLatitude: null,
            HomeLongitude: null,
            HomeGeocodedAtUtc: null));

    public Task<StoredUserProfile?> FindAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_row is not null && _row.UserId == userId ? _row : null);

    public async Task<StoredUserProfile?> GetOrCreateAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var existing = await FindAsync(userId, cancellationToken);
        return existing ?? (_row = new StoredUserProfile(userId, string.Empty, "sv", "SEK", null, null, null, null, null));
    }

    public Task UpdateAsync(
        StoredUserProfile profile,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (_row is null || _row.UserId != profile.UserId)
        {
            throw new InvalidOperationException("No profile row to update — registration writes one.");
        }

        _row = profile;
        Writes++;
        LastUpdatedAtUtc = updatedAtUtc;

        return Task.CompletedTask;
    }
}

internal sealed class FakeGeocoder : IGeocoder
{
    public GeocodeResult Result { get; set; } = GeocodeResult.Failed("FakeGeocoder was not told an answer");

    public List<GeocodeQuery> Requests { get; } = [];

    public Task<GeocodeResult> GeocodeAsync(
        GeocodeQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        Requests.Add(query);

        return Task.FromResult(Result);
    }
}
