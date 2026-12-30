using Kvitton.Application.Email;
using Microsoft.Extensions.Logging;

namespace Kvitton.Infrastructure.Email;

public sealed class LoggingEmailSender : IEmailSender
{
    private readonly ILogger<LoggingEmailSender> _logger;

    public LoggingEmailSender(ILogger<LoggingEmailSender> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);

        _logger = logger;
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        cancellationToken.ThrowIfCancellationRequested();

        _logger.LogInformation(
            "Email not sent — the Log provider is configured (spec §19 Email:Provider). " +
            "To: {Recipient}. Subject: {Subject}.{NewLine}{Body}",
            message.To,
            message.Subject,
            Environment.NewLine,
            message.Body);

        return Task.CompletedTask;
    }
}
