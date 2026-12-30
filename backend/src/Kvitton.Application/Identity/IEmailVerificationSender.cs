namespace Kvitton.Application.Identity;

public interface IEmailVerificationSender
{
    public Task SendAsync(string email, CancellationToken cancellationToken = default);
}
