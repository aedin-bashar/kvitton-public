using Kvitton.Application.Identity;
using Kvitton.Application.Profile;

namespace Kvitton.Application.Tests.Profile;

internal sealed class FakeUserProfileStore : IUserProfileStore
{
    private StoredUserProfile? _row;

    public StoredUserProfile? Row => _row;

    public DateTimeOffset? LastUpdatedAtUtc { get; private set; }

    public int Writes { get; private set; }

    public CancellationToken LastToken { get; private set; }

    public FakeUserProfileStore Seed(StoredUserProfile row)
    {
        _row = row;

        return this;
    }

    public Task<StoredUserProfile?> FindAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        LastToken = cancellationToken;

        return Task.FromResult(_row is not null && _row.UserId == userId ? _row : null);
    }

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

        LastToken = cancellationToken;

        if (_row is null || _row.UserId != profile.UserId)
        {
            throw new InvalidOperationException("No profile row to update — registration writes one.");
        }

        _row = profile;
        LastUpdatedAtUtc = updatedAtUtc;
        Writes++;

        return Task.CompletedTask;
    }
}

internal sealed class StubAccountLookup : IIdentityService
{
    private readonly AccountSummary? _account;

    private StubAccountLookup(AccountSummary? account) => _account = account;

    public static StubAccountLookup Returning(Guid userId, string email, bool emailVerified) =>
        new(new AccountSummary(userId, email, [KvittonRoles.User], emailVerified));

    public static StubAccountLookup Empty() => new(account: null);

    public Task<AccountSummary?> GetAccountAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_account);

    public Task<RegistrationResult> RegisterAsync(
        string email, string password, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PasswordSignInResult> CheckPasswordAsync(
        string email, string password, LoginContext login, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<EmailConfirmationResult> ConfirmEmailAsync(
        Guid userId, string token, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task PasswordChangedAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<PasswordResetResult> ResetPasswordAsync(
        Guid userId, string token, string newPassword, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PasswordChangeResult> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<string>> GetRolesAsync(
        Guid userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<RoleChangeResult> AddToRoleAsync(
        Guid userId, string role, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<RoleChangeResult> RemoveFromRoleAsync(
        Guid userId, string role, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<bool> SetLockoutAsync(
        Guid userId, DateTimeOffset? lockoutEndUtc, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<RoleChangeResult> SetRolesAsync(
        Guid userId, IReadOnlyList<string> roles, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
