using System.Globalization;
using System.Text;
using Kvitton.Application.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Email;

public sealed class FileEmailSender : IEmailSender
{
    private const int RecipientLength = 64;

    private readonly IOptionsMonitor<EmailOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<FileEmailSender> _logger;

    public FileEmailSender(
        IOptionsMonitor<EmailOptions> options,
        TimeProvider timeProvider,
        ILogger<FileEmailSender> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    internal static string SanitiseRecipient(string recipient)
    {
        var safe = new StringBuilder(RecipientLength);

        foreach (var character in recipient.AsSpan())
        {
            if (safe.Length == RecipientLength)
            {
                break;
            }

            safe.Append(char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' or '@'
                ? character
                : '_');
        }

        var result = safe.ToString().Trim('.');

        return result.Length == 0 ? "unknown" : result;
    }

    internal static string FileNameFor(DateTimeOffset instant, string recipient, string unique) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{instant.UtcDateTime:yyyyMMdd-HHmmss-fff}-{SanitiseRecipient(recipient)}-{unique}.eml");

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var options = _options.CurrentValue;

        var directory = options.FileDirectory
            ?? throw new InvalidOperationException("Email:FileDirectory is not configured.");

        var mime = MimeComposer.Compose(message, options.From);

        Directory.CreateDirectory(directory);

        var name = FileNameFor(
            _timeProvider.GetUtcNow(),
            message.To,
            Guid.NewGuid().ToString("N")[..8]);

        var path = Path.Combine(directory, name);

        await using (var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            useAsync: true))
        {
            await mime.WriteToAsync(stream, cancellationToken).ConfigureAwait(false);
        }

        _logger.LogInformation("Wrote an email to {Path} — nothing was sent.", path);
    }
}
