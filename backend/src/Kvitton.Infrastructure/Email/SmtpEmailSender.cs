using Kvitton.Application.Email;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Email;

public sealed class SmtpEmailSender : IEmailSender
{
    private readonly IOptionsMonitor<EmailOptions> _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptionsMonitor<EmailOptions> options, ILogger<SmtpEmailSender> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options;
        _logger = logger;
    }

    internal static SecureSocketOptions SecurityFor(int port, bool useStartTls) => port switch
    {
        465 => SecureSocketOptions.SslOnConnect,
        _ when useStartTls => SecureSocketOptions.StartTls,
        _ => SecureSocketOptions.None,
    };

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var options = _options.CurrentValue;

        var host = options.SmtpHost
            ?? throw new InvalidOperationException("Email:SmtpHost is not configured.");

        var port = options.SmtpPort
            ?? throw new InvalidOperationException("Email:SmtpPort is not configured.");

        var security = SecurityFor(port, options.UseStartTls);

        using var client = new SmtpClient();

        await client.ConnectAsync(host, port, security, cancellationToken).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(options.UserName))
        {
            await client
                .AuthenticateAsync(options.UserName, options.Password ?? string.Empty, cancellationToken)
                .ConfigureAwait(false);
        }

        await client
            .SendAsync(MimeComposer.Compose(message, options.From), cancellationToken)
            .ConfigureAwait(false);

        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Sent one message over SMTP to {SmtpHost}:{SmtpPort} ({Security}).",
            host,
            port,
            security);
    }
}
