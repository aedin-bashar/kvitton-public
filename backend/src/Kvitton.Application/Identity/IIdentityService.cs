namespace Kvitton.Application.Identity;

public interface IIdentityService
{
    public Task<RegistrationResult> RegisterAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default);

    public Task<PasswordSignInResult> CheckPasswordAsync(
        string email,
        string password,
        LoginContext login, CancellationToken cancellationToken = default);

    public Task<EmailConfirmationResult> ConfirmEmailAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken = default);

    public Task PasswordChangedAsync(Guid userId, CancellationToken cancellationToken);

    public Task<PasswordResetResult> ResetPasswordAsync(
        Guid userId,
        string token,
        string newPassword,
        CancellationToken cancellationToken = default);

    public Task<PasswordChangeResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<string>> GetRolesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<AccountSummary?> GetAccountAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<RoleChangeResult> AddToRoleAsync(
        Guid userId,
        string role,
        CancellationToken cancellationToken = default);

    public Task<RoleChangeResult> RemoveFromRoleAsync(
        Guid userId,
        string role,
        CancellationToken cancellationToken = default);

    public Task<bool> SetLockoutAsync(
        Guid userId,
        DateTimeOffset? lockoutEndUtc,
        CancellationToken cancellationToken = default);

    public Task<RoleChangeResult> SetRolesAsync(
        Guid userId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default);
}
