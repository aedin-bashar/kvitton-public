using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.Endpoints;

internal sealed class StubIdentityService : IIdentityService
{
    public RegistrationResult RegistrationResult { get; set; } =
        RegistrationResult.Success(Guid.NewGuid());

    public RoleChangeResult RoleChangeResult { get; set; } = RoleChangeResult.Success();

    public List<string> GrantedRoles { get; } = [];

    public List<string> RegisteredEmails { get; } = [];

    public PasswordSignInResult PasswordSignInResult { get; set; } =
        PasswordSignInResult.InvalidCredentials();

    public IReadOnlyList<string> Roles { get; set; } = [];

    public List<string> CheckedEmails { get; } = [];

    public AccountSummary? Account { get; set; }

    public EmailConfirmationResult ConfirmationResult { get; set; } =
        EmailConfirmationResult.InvalidToken();

    public List<(Guid UserId, string Token)> ConfirmedTokens { get; } = [];

    public Task<RegistrationResult> RegisterAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        RegisteredEmails.Add(email);

        return Task.FromResult(RegistrationResult);
    }

    public Task<RoleChangeResult> AddToRoleAsync(
        Guid userId,
        string role,
        CancellationToken cancellationToken = default)
    {
        GrantedRoles.Add(role);

        return Task.FromResult(RoleChangeResult);
    }

    public Task<PasswordSignInResult> CheckPasswordAsync(
        string email,
        string password,
        LoginContext login, CancellationToken cancellationToken = default)
    {
        CheckedEmails.Add(email);

        return Task.FromResult(PasswordSignInResult);
    }

    public Task<IReadOnlyList<string>> GetRolesAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Roles);

    public Task<AccountSummary?> GetAccountAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Account);

    public Task<EmailConfirmationResult> ConfirmEmailAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken = default)
    {
        ConfirmedTokens.Add((userId, token));

        return Task.FromResult(ConfirmationResult);
    }

    public PasswordResetResult ResetResult { get; set; } = PasswordResetResult.InvalidToken();

    public List<(Guid UserId, string Token, string NewPassword)> ResetAttempts { get; } = [];

    public Task PasswordChangedAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<PasswordResetResult> ResetPasswordAsync(
        Guid userId,
        string token,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ResetAttempts.Add((userId, token, newPassword));

        return Task.FromResult(ResetResult);
    }

    public PasswordChangeResult PasswordChangeResult { get; set; } = PasswordChangeResult.Success();

    public List<(Guid UserId, string CurrentPassword, string NewPassword)> PasswordChanges { get; } = [];

    public Task<PasswordChangeResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        PasswordChanges.Add((userId, currentPassword, newPassword));

        return Task.FromResult(PasswordChangeResult);
    }

    public Task<RoleChangeResult> RemoveFromRoleAsync(
        Guid userId,
        string role,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Not used by the register endpoint.");

    public Task<bool> SetLockoutAsync(
        Guid userId,
        DateTimeOffset? lockoutEndUtc,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Not used by the register endpoint.");

    public Task<RoleChangeResult> SetRolesAsync(
        Guid userId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Not used by the register endpoint.");
}
