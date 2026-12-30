using Kvitton.Application.Email;
using MimeKit;
using MimeKit.Text;

namespace Kvitton.Infrastructure.Email;

internal static class MimeComposer
{
    public static MimeMessage Compose(EmailMessage message, string from)
    {
        ArgumentNullException.ThrowIfNull(message);

        var mime = new MimeMessage();

        mime.From.Add(MailboxAddress.Parse(from));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new TextPart(TextFormat.Plain) { Text = message.Body };

        return mime;
    }
}
