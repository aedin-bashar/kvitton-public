using Kvitton.Application.Email;
using Kvitton.Infrastructure.Email;

namespace Kvitton.Infrastructure.Tests.Email;

public class MimeComposerTests
{
    private static readonly EmailMessage Message = new(
        "someone@example.com",
        "Bekräfta din e-postadress",
        "Hej!\n\nhttps://kvitton.example/verify-email?userId=1&token=x\n");

    [Fact]
    public void The_composed_message_carries_the_configured_sender_and_the_plain_text_body()
    {
        var mime = MimeComposer.Compose(Message, "no-reply@kvitton.example");

        Assert.Equal("no-reply@kvitton.example", mime.From.Mailboxes.Single().Address);
        Assert.Equal("someone@example.com", mime.To.Mailboxes.Single().Address);
        Assert.Equal("Bekräfta din e-postadress", mime.Subject);
        Assert.Contains("verify-email", mime.TextBody, StringComparison.Ordinal);

        Assert.Null(mime.HtmlBody);
    }

    [Fact]
    public void The_sender_comes_from_configuration_and_not_from_the_message()
    {
        var mime = MimeComposer.Compose(Message, "billing@kvitton.example");

        Assert.Equal("billing@kvitton.example", mime.From.Mailboxes.Single().Address);
    }

    [Fact]
    public void A_swedish_body_survives_being_written_out_and_read_back()
    {
        var message = new EmailMessage(
            "someone@example.com",
            "Återställ ditt lösenord",
            "Länken gäller i en timme.\n\nhttps://kvitton.example/reset-password?userId=6f9619ff-8b86-d011-b42d-00c04fc964ff&token=CfDJ8Nrq" +
            new string('a', 200) + "\n");

        using var stream = new MemoryStream();

        MimeComposer.Compose(message, "no-reply@kvitton.example").WriteTo(stream);

        stream.Position = 0;

        var read = MimeKit.MimeMessage.Load(stream);

        Assert.Equal("Återställ ditt lösenord", read.Subject);
        Assert.Contains("Länken gäller i en timme.", read.TextBody, StringComparison.Ordinal);

        Assert.Contains(
            "https://kvitton.example/reset-password?userId=6f9619ff-8b86-d011-b42d-00c04fc964ff&token=CfDJ8Nrq" + new string('a', 200),
            read.TextBody,
            StringComparison.Ordinal);
    }
}
