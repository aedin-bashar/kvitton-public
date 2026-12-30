using System.Globalization;
using System.Text;
using Kvitton.Application.Email;
using Kvitton.Application.Profile;
using Kvitton.Application.Reminders;
using Kvitton.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace Kvitton.Infrastructure.Notifications;

public sealed class ExpiryReminderNotifier : IExpiryReminderNotifier
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IEmailSender _emailSender;
    private readonly IUserProfileStore _profiles;
    private readonly ILogger<ExpiryReminderNotifier> _logger;

    public ExpiryReminderNotifier(
        UserManager<ApplicationUser> users,
        IEmailSender emailSender,
        IUserProfileStore profiles,
        ILogger<ExpiryReminderNotifier> logger)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(emailSender);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(logger);

        _users = users;
        _emailSender = emailSender;
        _profiles = profiles;
        _logger = logger;
    }

    public async Task<bool> NotifyAsync(
        ExpiryReminderDigest digest,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(digest);

        cancellationToken.ThrowIfCancellationRequested();

        var user = await _users.FindByIdAsync(digest.UserId.ToString()).ConfigureAwait(false);

        if (user is null || string.IsNullOrWhiteSpace(user.Email))
        {
            _logger.LogWarning(
                "No expiry reminder sent for {UserId}: the account has no email address.",
                digest.UserId);

            return false;
        }

        var profile = await _profiles.FindAsync(digest.UserId, cancellationToken).ConfigureAwait(false);

        await _emailSender
            .SendAsync(Compose(user.Email, digest, profile?.LanguageCode), cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Sent an expiry reminder to {UserId}: {WarrantyCount} warranty(ies), "
            + "{ReturnWindowCount} return window(s).",
            digest.UserId,
            digest.Warranties.Count,
            digest.ReturnWindows.Count);

        return true;
    }

    private sealed record Text(
        string Subject,
        string Greeting,
        string Intro,
        string WarrantiesHeading,
        string WarrantyLine,
        string ReturnWindowsHeading,
        string ReturnWindowLine,
        string UnknownMerchant,
        string Closing);

    private static readonly IReadOnlyDictionary<string, Text> Texts = new Dictionary<string, Text>
    {
        [EmailLanguage.Swedish] = new Text(
            Subject: "Påminnelse från Kvitton",
            Greeting: "Hej!",
            Intro: "Det här är en påminnelse från Kvitton.",
            WarrantiesHeading: "Garantier som snart går ut:",
            WarrantyLine: "  • {0} – garantin går ut {1}",
            ReturnWindowsHeading: "Öppet köp som snart löper ut:",
            ReturnWindowLine: "  • {0} – sista dagen för öppet köp är {1}",
            UnknownMerchant: "okänd butik",
            Closing: "Logga in i Kvitton för att se detaljerna."),
        [EmailLanguage.English] = new Text(
            Subject: "Reminder from Kvitton",
            Greeting: "Hi!",
            Intro: "This is a reminder from Kvitton.",
            WarrantiesHeading: "Warranties expiring soon:",
            WarrantyLine: "  • {0} – the warranty expires {1}",
            ReturnWindowsHeading: "Return windows closing soon:",
            ReturnWindowLine: "  • {0} – the last day to return is {1}",
            UnknownMerchant: "unknown shop",
            Closing: "Log in to Kvitton to see the details."),
    };

    internal static EmailMessage Compose(string to, ExpiryReminderDigest digest, string? languageCode = null)
    {
        var text = Texts[EmailLanguage.Normalize(languageCode)];

        var body = new StringBuilder();

        body.AppendLine(text.Greeting);
        body.AppendLine();
        body.AppendLine(text.Intro);

        if (digest.Warranties.Count > 0)
        {
            body.AppendLine();
            body.AppendLine(text.WarrantiesHeading);

            foreach (var warranty in digest.Warranties)
            {
                body.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    text.WarrantyLine,
                    warranty.ProductName,
                    warranty.ExpiresOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            }
        }

        if (digest.ReturnWindows.Count > 0)
        {
            body.AppendLine();
            body.AppendLine(text.ReturnWindowsHeading);

            foreach (var window in digest.ReturnWindows)
            {
                var shop = string.IsNullOrWhiteSpace(window.MerchantName)
                    ? text.UnknownMerchant
                    : window.MerchantName;

                body.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    text.ReturnWindowLine,
                    shop,
                    window.ReturnDeadline.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            }
        }

        body.AppendLine();
        body.AppendLine(text.Closing);

        return new EmailMessage(to, text.Subject, body.ToString().TrimEnd() + "\n");
    }
}
