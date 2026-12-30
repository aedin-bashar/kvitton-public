using Kvitton.Application.Common;
using Kvitton.Application.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Identity;

public sealed class IdentityService : IIdentityService
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly RoleManager<ApplicationRole> _roles;
    private readonly KvittonDbContext _context;
    private readonly IClock _clock;
    private readonly AccountSecurity _security;

    public IdentityService(
        UserManager<ApplicationUser> users,
        SignInManager<ApplicationUser> signIn,
        RoleManager<ApplicationRole> roles,
        KvittonDbContext context,
        IClock clock,
        AccountSecurity security)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(signIn);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(clock);

        _users = users;
        _signIn = signIn;
        _roles = roles;
        _context = context;
        _clock = clock;
        _security = security;
    }

    public async Task<RegistrationResult> RegisterAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (await _users.FindByEmailAsync(email).ConfigureAwait(false) is not null)
        {
            return RegistrationResult.EmailAlreadyRegistered();
        }

        var user = new ApplicationUser(email) { Email = email };

        await using var transaction = await _context.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        var result = await _users.CreateAsync(user, password).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            return IsDuplicate(result)
                ? RegistrationResult.EmailAlreadyRegistered()
                : RegistrationResult.Rejected(Describe(result));
        }

        var now = _clock.UtcNow;

        _context.UserProfiles.Add(new UserProfile
        {
            UserId = user.Id,
            DisplayName = string.Empty,
            LanguageCode = "sv",
            CurrencyCode = "SEK",
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        });

        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return RegistrationResult.Success(user.Id);
    }

    public async Task<PasswordSignInResult> CheckPasswordAsync(
        string email,
        string password,
        LoginContext login, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await _users.FindByEmailAsync(email).ConfigureAwait(false);

        if (user is null)
        {
            return PasswordSignInResult.InvalidCredentials();
        }

        var result = await _signIn
            .CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            if (user.TwoFactorEnabled)
            {
                if (string.IsNullOrWhiteSpace(login.Code))
                {
                    return new PasswordSignInResult(PasswordSignInOutcome.SecondFactorRequired, null);
                }

                if (!await _security.VerifyAsync(user, login.Code).ConfigureAwait(false))
                {
                    return PasswordSignInResult.InvalidCredentials();
                }
            }

            await _security.NotifyNewBrowserAsync(user, login.BrowserId, cancellationToken).ConfigureAwait(false);
            return PasswordSignInResult.Success(user.Id, user.EmailConfirmed);
        }

        if (result.IsLockedOut)
        {
            return PasswordSignInResult.LockedOut();
        }

        return result.IsNotAllowed
            ? PasswordSignInResult.EmailNotConfirmed()
            : PasswordSignInResult.InvalidCredentials();
    }

    public async Task PasswordChangedAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await FindAsync(userId).ConfigureAwait(false);
        if (user is not null)
        {
            await _security.PasswordChangedAsync(user, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<PasswordResetResult> ResetPasswordAsync(
        Guid userId,
        string token,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await FindAsync(userId).ConfigureAwait(false);

        if (user is null)
        {
            return PasswordResetResult.InvalidToken();
        }

        var result = await _users
            .ResetPasswordAsync(user, token, newPassword)
            .ConfigureAwait(false);

        if (!result.Succeeded)
        {
            return result.Errors.Any(error => error.Code == "InvalidToken")
                ? PasswordResetResult.InvalidToken()
                : PasswordResetResult.Rejected(Describe(result));
        }

        await ClearLockoutAsync(user).ConfigureAwait(false);

        return PasswordResetResult.Success();
    }

    private async Task ClearLockoutAsync(ApplicationUser user)
    {
        await _users.ResetAccessFailedCountAsync(user).ConfigureAwait(false);
        await _users.SetLockoutEndDateAsync(user, null).ConfigureAwait(false);
    }

    public async Task<PasswordChangeResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await FindAsync(userId).ConfigureAwait(false);

        if (user is null)
        {
            return PasswordChangeResult.IncorrectPassword();
        }

        var result = await _users
            .ChangePasswordAsync(user, currentPassword, newPassword)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            return PasswordChangeResult.Success();
        }

        return result.Errors.Any(error => error.Code == "PasswordMismatch")
            ? PasswordChangeResult.IncorrectPassword()
            : PasswordChangeResult.Rejected(Describe(result));
    }

    public async Task<IReadOnlyList<string>> GetRolesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await FindAsync(userId).ConfigureAwait(false);

        return user is null
            ? []
            : (IReadOnlyList<string>)await _users.GetRolesAsync(user).ConfigureAwait(false);
    }

    public async Task<AccountSummary?> GetAccountAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await FindAsync(userId).ConfigureAwait(false);

        if (user is null)
        {
            return null;
        }

        var roles = await _users.GetRolesAsync(user).ConfigureAwait(false);

        return new AccountSummary(
            user.Id,
            user.Email ?? user.UserName ?? string.Empty,
            [.. roles],
            user.EmailConfirmed);
    }

    public async Task<EmailConfirmationResult> ConfirmEmailAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await FindAsync(userId).ConfigureAwait(false);

        if (user is null)
        {
            return EmailConfirmationResult.InvalidToken();
        }

        var alreadyVerified = user.EmailConfirmed;

        var result = await _users.ConfirmEmailAsync(user, token).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            return EmailConfirmationResult.InvalidToken();
        }

        return alreadyVerified
            ? EmailConfirmationResult.AlreadyVerified()
            : EmailConfirmationResult.Success();
    }

    public async Task<RoleChangeResult> AddToRoleAsync(
        Guid userId,
        string role,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await FindAsync(userId).ConfigureAwait(false);

        if (user is null)
        {
            return RoleChangeResult.UserNotFound();
        }

        if (!await _roles.RoleExistsAsync(role).ConfigureAwait(false))
        {
            return RoleChangeResult.RoleNotFound();
        }

        if (await _users.IsInRoleAsync(user, role).ConfigureAwait(false))
        {
            return RoleChangeResult.Success();
        }

        var result = await _users.AddToRoleAsync(user, role).ConfigureAwait(false);

        return result.Succeeded
            ? RoleChangeResult.Success()
            : RoleChangeResult.Failed(Describe(result));
    }

    public async Task<RoleChangeResult> RemoveFromRoleAsync(
        Guid userId,
        string role,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await FindAsync(userId).ConfigureAwait(false);

        if (user is null)
        {
            return RoleChangeResult.UserNotFound();
        }

        if (!await _users.IsInRoleAsync(user, role).ConfigureAwait(false))
        {
            return RoleChangeResult.Success();
        }

        var result = await _users.RemoveFromRoleAsync(user, role).ConfigureAwait(false);

        return result.Succeeded
            ? RoleChangeResult.Success()
            : RoleChangeResult.Failed(Describe(result));
    }

    public async Task<bool> SetLockoutAsync(
        Guid userId,
        DateTimeOffset? lockoutEndUtc,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await FindAsync(userId).ConfigureAwait(false);

        if (user is null)
        {
            return false;
        }

        if (lockoutEndUtc is null)
        {
            await ClearLockoutAsync(user).ConfigureAwait(false);

            return true;
        }

        await _users.SetLockoutEnabledAsync(user, true).ConfigureAwait(false);
        await _users.SetLockoutEndDateAsync(user, lockoutEndUtc.Value).ConfigureAwait(false);

        return true;
    }

    public async Task<RoleChangeResult> SetRolesAsync(
        Guid userId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(roles);

        var user = await FindAsync(userId).ConfigureAwait(false);

        if (user is null)
        {
            return RoleChangeResult.UserNotFound();
        }

        var current = await _users.GetRolesAsync(user).ConfigureAwait(false);

        var toAdd = roles.Except(current, StringComparer.Ordinal).ToArray();
        var toRemove = current.Except(roles, StringComparer.Ordinal).ToArray();

        foreach (var role in toAdd)
        {
            if (!await _roles.RoleExistsAsync(role).ConfigureAwait(false))
            {
                return RoleChangeResult.RoleNotFound();
            }
        }

        if (toRemove.Length > 0)
        {
            var removed = await _users.RemoveFromRolesAsync(user, toRemove).ConfigureAwait(false);

            if (!removed.Succeeded)
            {
                return RoleChangeResult.Failed(Describe(removed));
            }
        }

        if (toAdd.Length > 0)
        {
            var added = await _users.AddToRolesAsync(user, toAdd).ConfigureAwait(false);

            if (!added.Succeeded)
            {
                return RoleChangeResult.Failed(Describe(added));
            }
        }

        return RoleChangeResult.Success();
    }

    private Task<ApplicationUser?> FindAsync(Guid userId) =>
        _users.FindByIdAsync(userId.ToString());

    private static bool IsDuplicate(IdentityResult result) =>
        result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName");

    private static IReadOnlyList<string> Describe(IdentityResult result) =>
        [.. result.Errors.Select(error => error.Description)];
}
