using Kvitton.Application.Email;
using Kvitton.Application.Identity;
using Kvitton.Application.Profile;
using Kvitton.Infrastructure.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Identity;

public sealed class PasswordResetSender : IPasswordResetSender
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IEmailSender _emailSender;
    private readonly IUserProfileStore _profiles;
    private readonly IOptionsMonitor<EmailOptions> _options;
    private readonly ILogger<PasswordResetSender> _logger;

    public PasswordResetSender(
        UserManager<ApplicationUser> users,
        IEmailSender emailSender,
        IUserProfileStore profiles,
        IOptionsMonitor<EmailOptions> options,
        ILogger<PasswordResetSender> logger)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(emailSender);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _users = users;
        _emailSender = emailSender;
        _profiles = profiles;
        _options = options;
        _logger = logger;
    }

    internal static string BuildResetLink(string appBaseUrl, Guid userId, string token) =>
        $"{appBaseUrl.TrimEnd('/')}/reset-password" +
        $"?userId={userId}" +
        $"&token={Uri.EscapeDataString(token)}";

    private sealed record Text(string Subject, Func<string, string> Body);

    private static readonly IReadOnlyDictionary<string, Text> Texts = new Dictionary<string, Text>
    {
        [EmailLanguage.Swedish] = new Text(
            "Återställ ditt lösenord",
            link => $"""
            Hej!

            Någon har begärt ett nytt lösenord för ditt Kvitton-konto. Välj ett nytt
            lösenord här:

            {link}

            Länken gäller i en timme och kan bara användas en gång. När du har valt ett
            nytt lösenord loggas alla dina enheter ut och du får logga in igen.

            Om du inte har begärt det här kan du ignorera mejlet — ditt lösenord ändras
            inte förrän någon öppnar länken.
            """),
        [EmailLanguage.English] = new Text(
            "Reset your password",
            link => $"""
            Hi!

            Someone requested a new password for your Kvitton account. Choose a new
            password here:

            {link}

            The link is valid for one hour and can only be used once. Once you have
            chosen a new password, every device is signed out and you will need to
            log in again.

            If you did not request this, you can ignore this email — your password will
            not change unless someone opens the link.
            """),
    };

    internal static EmailMessage Compose(string to, string resetLink, string? languageCode = null)
    {
        var text = Texts[EmailLanguage.Normalize(languageCode)];

        return new(to, text.Subject, text.Body(resetLink));
    }

    public async Task SendAsync(string email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);

        cancellationToken.ThrowIfCancellationRequested();

        var user = await _users.FindByEmailAsync(email).ConfigureAwait(false);

        if (user is null)
        {
            _logger.LogDebug("No password reset email sent: no account has that address.");

            return;
        }

        var token = await _users.GeneratePasswordResetTokenAsync(user).ConfigureAwait(false);

        var link = BuildResetLink(_options.CurrentValue.AppBaseUrl, user.Id, token);

        var profile = await _profiles.FindAsync(user.Id, cancellationToken).ConfigureAwait(false);

        await _emailSender
            .SendAsync(Compose(email, link, profile?.LanguageCode), cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation("Sent a password reset email for {UserId}.", user.Id);
    }
}
