using Kvitton.Application.Email;
using Kvitton.Application.Identity;
using Kvitton.Application.Profile;
using Kvitton.Infrastructure.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Identity;

public sealed class EmailVerificationSender : IEmailVerificationSender
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IEmailSender _emailSender;
    private readonly IUserProfileStore _profiles;
    private readonly IOptionsMonitor<EmailOptions> _options;
    private readonly ILogger<EmailVerificationSender> _logger;

    public EmailVerificationSender(
        UserManager<ApplicationUser> users,
        IEmailSender emailSender,
        IUserProfileStore profiles,
        IOptionsMonitor<EmailOptions> options,
        ILogger<EmailVerificationSender> logger)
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

    internal static string BuildVerificationLink(string appBaseUrl, Guid userId, string token) =>
        $"{appBaseUrl.TrimEnd('/')}/verify-email" +
        $"?userId={userId}" +
        $"&token={Uri.EscapeDataString(token)}";

    private sealed record Text(string Subject, Func<string, string> Body);

    private static readonly IReadOnlyDictionary<string, Text> Texts = new Dictionary<string, Text>
    {
        [EmailLanguage.Swedish] = new Text(
            "Bekräfta din e-postadress",
            link => $"""
            Hej!

            Bekräfta din e-postadress för att kunna ladda upp kvitton i Kvitton:

            {link}

            Länken gäller i 24 timmar. Du kan använda appen redan nu — det är bara
            uppladdning av kvitton som kräver en bekräftad adress.

            Om du inte har skapat ett konto hos Kvitton kan du ignorera det här mejlet.
            """),
        [EmailLanguage.English] = new Text(
            "Confirm your email address",
            link => $"""
            Hi!

            Confirm your email address so you can upload receipts in Kvitton:

            {link}

            The link is valid for 24 hours. You can use the app right away — only
            uploading receipts requires a confirmed address.

            If you did not create a Kvitton account, you can ignore this email.
            """),
    };

    internal static EmailMessage Compose(string to, string verificationLink, string? languageCode = null)
    {
        var text = Texts[EmailLanguage.Normalize(languageCode)];

        return new(to, text.Subject, text.Body(verificationLink));
    }

    public async Task SendAsync(string email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);

        cancellationToken.ThrowIfCancellationRequested();

        var user = await _users.FindByEmailAsync(email).ConfigureAwait(false);

        if (user is null)
        {
            _logger.LogDebug("No verification email sent: no account has that address.");

            return;
        }

        if (user.EmailConfirmed)
        {
            _logger.LogDebug(
                "No verification email sent to {UserId}: the address is already verified.",
                user.Id);

            return;
        }

        var token = await _users.GenerateEmailConfirmationTokenAsync(user).ConfigureAwait(false);

        var link = BuildVerificationLink(_options.CurrentValue.AppBaseUrl, user.Id, token);

        var profile = await _profiles.FindAsync(user.Id, cancellationToken).ConfigureAwait(false);

        await _emailSender
            .SendAsync(Compose(email, link, profile?.LanguageCode), cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation("Sent a verification email for {UserId}.", user.Id);
    }
}
