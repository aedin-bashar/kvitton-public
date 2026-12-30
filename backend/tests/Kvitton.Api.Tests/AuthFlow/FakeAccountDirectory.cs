using System.Globalization;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.AuthFlow;

internal sealed class FakeAccount
{
    public Guid Id { get; } = Guid.NewGuid();

    public required string Email { get; set; }

    public required string Password { get; set; }

    public bool EmailVerified { get; set; }

    public List<string> Roles { get; } = [];

    public int FailedAttempts { get; set; }

    public bool IsLockedOut { get; set; }

    public int SecurityStamp { get; set; }
}

internal sealed class FakeAccountDirectory
{
    private readonly Lock _gate = new();
    private readonly List<FakeAccount> _accounts = [];

    public const int MaxFailedAttempts = 5;

    public FakeAccount Add(
        string email,
        string password,
        bool emailVerified = false,
        params string[] roles)
    {
        var account = new FakeAccount
        {
            Email = email,
            Password = password,
            EmailVerified = emailVerified,
        };

        account.Roles.AddRange(roles);

        lock (_gate)
        {
            _accounts.Add(account);
        }

        return account;
    }

    public FakeAccount? Find(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        lock (_gate)
        {
            return _accounts.Find(account =>
                string.Equals(account.Email, email.Trim(), StringComparison.OrdinalIgnoreCase));
        }
    }

    public FakeAccount? Find(Guid id)
    {
        lock (_gate)
        {
            return _accounts.Find(account => account.Id == id);
        }
    }
}

internal static class FakeLinkToken
{
    public const string VerifyPurpose = "verify";
    public const string ResetPurpose = "reset";

    public static string Mint(string purpose, FakeAccount account) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{purpose}:{account.Id:N}:{account.SecurityStamp}");

    public static bool IsLiveFor(string? token, string purpose, FakeAccount account) =>
        string.Equals(token, Mint(purpose, account), StringComparison.Ordinal);
}

internal sealed class FakeIdentityService : IIdentityService
{
    private readonly FakeAccountDirectory _accounts;

    public FakeIdentityService(FakeAccountDirectory accounts) => _accounts = accounts;

    public Exception? RegistrationThrows { get; set; }

    public List<string> RegisteredEmails { get; } = [];

    public Task<RegistrationResult> RegisterAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (RegistrationThrows is not null)
        {
            return Task.FromException<RegistrationResult>(RegistrationThrows);
        }

        RegisteredEmails.Add(email);

        if (_accounts.Find(email) is not null)
        {
            return Task.FromResult(RegistrationResult.EmailAlreadyRegistered());
        }

        var failures = PolicyFailures(password);

        if (failures.Count > 0)
        {
            return Task.FromResult(RegistrationResult.Rejected(failures));
        }

        return Task.FromResult(RegistrationResult.Success(_accounts.Add(email, password).Id));
    }

    public Task<PasswordSignInResult> CheckPasswordAsync(
        string email,
        string password,
        LoginContext login, CancellationToken cancellationToken = default)
    {
        if (_accounts.Find(email) is not { } account)
        {
            return Task.FromResult(PasswordSignInResult.InvalidCredentials());
        }

        if (account.IsLockedOut)
        {
            return Task.FromResult(PasswordSignInResult.LockedOut());
        }

        if (!string.Equals(account.Password, password, StringComparison.Ordinal))
        {
            account.FailedAttempts++;

            if (account.FailedAttempts >= FakeAccountDirectory.MaxFailedAttempts)
            {
                account.IsLockedOut = true;

                return Task.FromResult(PasswordSignInResult.LockedOut());
            }

            return Task.FromResult(PasswordSignInResult.InvalidCredentials());
        }

        account.FailedAttempts = 0;

        return Task.FromResult(PasswordSignInResult.Success(account.Id, account.EmailVerified));
    }

    public Task<EmailConfirmationResult> ConfirmEmailAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken = default)
    {
        if (_accounts.Find(userId) is not { } account ||
            !FakeLinkToken.IsLiveFor(token, FakeLinkToken.VerifyPurpose, account))
        {
            return Task.FromResult(EmailConfirmationResult.InvalidToken());
        }

        if (account.EmailVerified)
        {
            return Task.FromResult(EmailConfirmationResult.AlreadyVerified());
        }

        account.EmailVerified = true;

        return Task.FromResult(EmailConfirmationResult.Success());
    }

    public Task PasswordChangedAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<PasswordResetResult> ResetPasswordAsync(
        Guid userId,
        string token,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (_accounts.Find(userId) is not { } account ||
            !FakeLinkToken.IsLiveFor(token, FakeLinkToken.ResetPurpose, account))
        {
            return Task.FromResult(PasswordResetResult.InvalidToken());
        }

        var failures = PolicyFailures(newPassword);

        if (failures.Count > 0)
        {
            return Task.FromResult(PasswordResetResult.Rejected(failures));
        }

        account.Password = newPassword;
        account.SecurityStamp++;
        account.IsLockedOut = false;
        account.FailedAttempts = 0;

        return Task.FromResult(PasswordResetResult.Success());
    }

    public Task<PasswordChangeResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (_accounts.Find(userId) is not { } account)
        {
            return Task.FromResult(PasswordChangeResult.IncorrectPassword());
        }

        if (!string.Equals(account.Password, currentPassword, StringComparison.Ordinal))
        {
            return Task.FromResult(PasswordChangeResult.IncorrectPassword());
        }

        var failures = PolicyFailures(newPassword);

        if (failures.Count > 0)
        {
            return Task.FromResult(PasswordChangeResult.Rejected(failures));
        }

        account.Password = newPassword;

        account.SecurityStamp++;

        return Task.FromResult(PasswordChangeResult.Success());
    }

    public Task<IReadOnlyList<string>> GetRolesAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>(
            _accounts.Find(userId) is { } account ? [.. account.Roles] : []);

    public Task<AccountSummary?> GetAccountAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(
            _accounts.Find(userId) is { } account
                ? new AccountSummary(account.Id, account.Email, [.. account.Roles], account.EmailVerified)
                : null);

    public Task<RoleChangeResult> AddToRoleAsync(
        Guid userId,
        string role,
        CancellationToken cancellationToken = default)
    {
        if (_accounts.Find(userId) is not { } account)
        {
            return Task.FromResult(RoleChangeResult.UserNotFound());
        }

        if (!account.Roles.Contains(role, StringComparer.Ordinal))
        {
            account.Roles.Add(role);
        }

        return Task.FromResult(RoleChangeResult.Success());
    }

    public Task<RoleChangeResult> RemoveFromRoleAsync(
        Guid userId,
        string role,
        CancellationToken cancellationToken = default)
    {
        if (_accounts.Find(userId) is not { } account)
        {
            return Task.FromResult(RoleChangeResult.UserNotFound());
        }

        account.Roles.RemoveAll(held => string.Equals(held, role, StringComparison.Ordinal));

        return Task.FromResult(RoleChangeResult.Success());
    }

    public Task<bool> SetLockoutAsync(
        Guid userId,
        DateTimeOffset? lockoutEndUtc,
        CancellationToken cancellationToken = default)
    {
        if (_accounts.Find(userId) is not { } account)
        {
            return Task.FromResult(false);
        }

        account.IsLockedOut = lockoutEndUtc is not null;

        if (lockoutEndUtc is null)
        {
            account.FailedAttempts = 0;
        }

        return Task.FromResult(true);
    }

    public Task<RoleChangeResult> SetRolesAsync(
        Guid userId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default)
    {
        if (_accounts.Find(userId) is not { } account)
        {
            return Task.FromResult(RoleChangeResult.UserNotFound());
        }

        if (roles.Any(role => !KvittonRoles.All.Contains(role, StringComparer.Ordinal)))
        {
            return Task.FromResult(RoleChangeResult.RoleNotFound());
        }

        account.Roles.Clear();
        account.Roles.AddRange(roles.Distinct(StringComparer.Ordinal));

        return Task.FromResult(RoleChangeResult.Success());
    }

    private static IReadOnlyList<string> PolicyFailures(string? password)
    {
        var failures = new List<string>();

        if (string.IsNullOrEmpty(password) || password.Length < 10)
        {
            failures.Add("Passwords must be at least 10 characters.");
        }

        if (password is null || !password.Any(char.IsUpper))
        {
            failures.Add("Passwords must have at least one uppercase ('A'-'Z').");
        }

        if (password is null || !password.Any(char.IsLower))
        {
            failures.Add("Passwords must have at least one lowercase ('a'-'z').");
        }

        if (password is null || !password.Any(char.IsDigit))
        {
            failures.Add("Passwords must have at least one digit ('0'-'9').");
        }

        return failures;
    }
}

internal sealed class FakeEmailVerificationSender : IEmailVerificationSender
{
    private readonly FakeAccountDirectory _accounts;

    public FakeEmailVerificationSender(FakeAccountDirectory accounts) => _accounts = accounts;

    public List<string> RequestedFor { get; } = [];

    public List<(string Email, Guid UserId, string Token)> Links { get; } = [];

    public Exception? Throws { get; set; }

    public Task SendAsync(string email, CancellationToken cancellationToken = default)
    {
        RequestedFor.Add(email);

        if (Throws is not null)
        {
            return Task.FromException(Throws);
        }

        if (_accounts.Find(email) is { } account)
        {
            Links.Add((email, account.Id, FakeLinkToken.Mint(FakeLinkToken.VerifyPurpose, account)));
        }

        return Task.CompletedTask;
    }

    public (Guid UserId, string Token)? LatestLinkFor(string email)
    {
        for (var index = Links.Count - 1; index >= 0; index--)
        {
            if (string.Equals(Links[index].Email, email, StringComparison.OrdinalIgnoreCase))
            {
                return (Links[index].UserId, Links[index].Token);
            }
        }

        return null;
    }
}

internal sealed class FakePasswordResetSender : IPasswordResetSender
{
    private readonly FakeAccountDirectory _accounts;

    public FakePasswordResetSender(FakeAccountDirectory accounts) => _accounts = accounts;

    public List<string> RequestedFor { get; } = [];

    public List<(string Email, Guid UserId, string Token)> Links { get; } = [];

    public Exception? Throws { get; set; }

    public Task SendAsync(string email, CancellationToken cancellationToken = default)
    {
        RequestedFor.Add(email);

        if (Throws is not null)
        {
            return Task.FromException(Throws);
        }

        if (_accounts.Find(email) is { } account)
        {
            Links.Add((email, account.Id, FakeLinkToken.Mint(FakeLinkToken.ResetPurpose, account)));
        }

        return Task.CompletedTask;
    }

    public (Guid UserId, string Token)? LatestLinkFor(string email)
    {
        for (var index = Links.Count - 1; index >= 0; index--)
        {
            if (string.Equals(Links[index].Email, email, StringComparison.OrdinalIgnoreCase))
            {
                return (Links[index].UserId, Links[index].Token);
            }
        }

        return null;
    }
}
