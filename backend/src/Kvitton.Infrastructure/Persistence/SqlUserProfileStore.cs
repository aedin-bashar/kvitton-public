using Kvitton.Application.Profile;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlUserProfileStore : IUserProfileStore
{
    private readonly KvittonDbContext _context;

    public SqlUserProfileStore(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<StoredUserProfile?> FindAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await _context.UserProfiles
            .AsNoTracking()
            .Where(row => row.UserId == userId)
            .Select(row => new StoredUserProfile(
                row.UserId,
                row.DisplayName,
                row.LanguageCode,
                row.CurrencyCode,
                row.HomeCity,
                row.HomeCountryCode,
                row.HomeLatitude,
                row.HomeLongitude,
                row.HomeGeocodedAtUtc))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<StoredUserProfile?> GetOrCreateAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var existing = await FindAsync(userId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return existing;
        }

        // Lock the unique UserId key range so simultaneous first reads cannot both insert.
        await _context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO [UserProfiles]
                ([Id], [UserId], [DisplayName], [LanguageCode], [CurrencyCode], [CreatedAtUtc], [UpdatedAtUtc])
            SELECT NEWID(), u.[Id], N'', 'sv', 'SEK', SYSUTCDATETIME(), SYSUTCDATETIME()
            FROM [Users] u
            WHERE u.[Id] = {userId}
              AND NOT EXISTS (
                  SELECT 1 FROM [UserProfiles] p WITH (UPDLOCK, HOLDLOCK)
                  WHERE p.[UserId] = u.[Id]
              );
            """, cancellationToken).ConfigureAwait(false);

        return await FindAsync(userId, cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(
        StoredUserProfile profile,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var row = await _context.UserProfiles
            .FirstOrDefaultAsync(candidate => candidate.UserId == profile.UserId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"No UserProfiles row for account {profile.UserId}. Registration creates one in the "
                + "same transaction as the account (P6-16a); an account made before that landed "
                + "needs the BackfillUserProfiles migration. See "
                + "docs/gaps/no-user-profile-on-registration.md.");

        row.DisplayName = profile.DisplayName ?? string.Empty;
        row.LanguageCode = profile.LanguageCode;
        row.CurrencyCode = profile.CurrencyCode;
        row.HomeCity = profile.HomeCity;
        row.HomeCountryCode = profile.HomeCountryCode;
        row.HomeLatitude = profile.HomeLatitude;
        row.HomeLongitude = profile.HomeLongitude;
        row.HomeGeocodedAtUtc = profile.HomeGeocodedAtUtc;
        row.UpdatedAtUtc = updatedAtUtc;

        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
