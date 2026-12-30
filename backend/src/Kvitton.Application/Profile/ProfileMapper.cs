namespace Kvitton.Application.Profile;

internal static class ProfileMapper
{
    public static ProfileView ToView(StoredUserProfile profile, bool emailVerified)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return new ProfileView(
            string.IsNullOrWhiteSpace(profile.DisplayName) ? null : profile.DisplayName,
            emailVerified,
            profile.LanguageCode,
            profile.CurrencyCode,
            profile.HomeCity);
    }
}

internal static class MissingProfile
{
    public static InvalidOperationException For(Guid userId) =>
        new($"Account {userId} is signed in but has no UserProfiles row. Registration creates one "
            + "in the same transaction as the account (P6-16a); an account made before that landed "
            + "needs the BackfillUserProfiles migration. See "
            + "docs/gaps/no-user-profile-on-registration.md.");
}
