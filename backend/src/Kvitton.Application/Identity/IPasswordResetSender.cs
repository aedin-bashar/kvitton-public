namespace Kvitton.Application.Identity;

public interface IPasswordResetSender
{
    public Task SendAsync(string email, CancellationToken cancellationToken = default);
}
