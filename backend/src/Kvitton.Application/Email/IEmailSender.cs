namespace Kvitton.Application.Email;

public sealed record EmailMessage(string To, string Subject, string Body);

public interface IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}
