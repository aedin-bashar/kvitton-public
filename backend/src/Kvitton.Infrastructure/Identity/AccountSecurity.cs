using Kvitton.Application.Common;
using Kvitton.Application.Email;
using Kvitton.Application.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OtpNet;

namespace Kvitton.Infrastructure.Identity;

public sealed class AccountSecurity(
    KvittonDbContext db,
    UserManager<ApplicationUser> users,
    IClock clock,
    ILogger<AccountSecurity> logger,
    IEmailSender? sender = null) : IAccountSecurity
{
    public Task<SecurityOverview?> ReadAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new SecurityOverview(u.PasswordChangedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);

    internal async Task NotifyNewBrowserAsync(ApplicationUser user, Guid browserId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        // Recognise cookies issued before the activity feed was retired, too.
        if (await db.SecurityEvents.AnyAsync(e => e.UserId == user.Id && e.BrowserId == browserId &&
            (e.Kind == "browser" || e.Kind == "login") && e.AtUtc > now.AddDays(-SecurityEvent.RetentionDays),
            cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        db.SecurityEvents.Add(new SecurityEvent
        {
            UserId = user.Id,
            Kind = "browser",
            BrowserId = browserId,
            AtUtc = now,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await NotifyAsync(user, true, now, cancellationToken).ConfigureAwait(false);
    }

    internal async Task PasswordChangedAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        user.PasswordChangedAtUtc = now;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await NotifyAsync(user, false, now, cancellationToken).ConfigureAwait(false);
    }

    private async Task NotifyAsync(ApplicationUser user, bool newBrowser, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!user.EmailConfirmed || user.Email is null || sender is null)
        {
            return;
        }

        try
        {
            var english = await db.UserProfiles.AnyAsync(p => p.UserId == user.Id && p.LanguageCode == "en",
                cancellationToken).ConfigureAwait(false);
            var subject = (english, newBrowser) switch
            {
                (true, true) => "New browser sign-in",
                (true, false) => "Password changed",
                (false, true) => "Inloggning från en ny webbläsare",
                _ => "Lösenordet har ändrats",
            };
            var advice = english
                ? "If this was not you, open Kvitton, change your password and sign out all devices."
                : "Om det inte var du, öppna Kvitton, byt lösenord och logga ut alla enheter.";
            await sender.SendAsync(new EmailMessage(user.Email, $"Kvitton – {subject}",
                $"{subject} ({now:yyyy-MM-dd HH:mm} UTC).\n\n{advice}"), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Account security notification could not be delivered for {UserId}.", user.Id);
        }
    }

    // Existing protected accounts still require a valid second factor at sign-in.
    internal async Task<bool> VerifyAsync(ApplicationUser user, string code)
    {
        var value = code.Trim().Replace(" ", string.Empty, StringComparison.Ordinal);
        if (value.Length == 6 && value.All(char.IsAsciiDigit))
        {
            var key = await users.GetAuthenticatorKeyAsync(user).ConfigureAwait(false);
            if (key is not null &&
                new Totp(Base32Encoding.ToBytes(key)).VerifyTotp(clock.UtcNow.UtcDateTime, value,
                    out var step, VerificationWindow.RfcSpecifiedNetworkDelay) &&
                (user.LastAuthenticatorUseUtc is null || step > user.LastAuthenticatorUseUtc.Value.ToUnixTimeSeconds() / 30))
            {
                // Persist the matched step, even when the device clock is slightly ahead.
                // Identity's concurrency stamp prevents simultaneous redemption.
                user.LastAuthenticatorUseUtc = DateTimeOffset.FromUnixTimeSeconds(step * 30);
                user.AccessFailedCount = 0;
                return (await users.UpdateAsync(user).ConfigureAwait(false)).Succeeded;
            }
        }
        else if (user.TwoFactorEnabled && value.Length is > 6 and <= 32 &&
            (await users.RedeemTwoFactorRecoveryCodeAsync(user, value).ConfigureAwait(false)).Succeeded)
        {
            await users.ResetAccessFailedCountAsync(user).ConfigureAwait(false);
            return true;
        }

        await users.AccessFailedAsync(user).ConfigureAwait(false);
        return false;
    }
}
