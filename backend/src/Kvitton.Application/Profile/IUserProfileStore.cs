namespace Kvitton.Application.Profile;

public sealed record StoredUserProfile(
    Guid UserId,
    string? DisplayName,
    string LanguageCode,
    string CurrencyCode,
    string? HomeCity,
    string? HomeCountryCode,
    decimal? HomeLatitude,
    decimal? HomeLongitude,
    DateTimeOffset? HomeGeocodedAtUtc);

public interface IUserProfileStore
{
    public Task<StoredUserProfile?> FindAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<StoredUserProfile?> GetOrCreateAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task UpdateAsync(
        StoredUserProfile profile,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default);
}
