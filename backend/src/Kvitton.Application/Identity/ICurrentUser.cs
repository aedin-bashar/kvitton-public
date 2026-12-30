namespace Kvitton.Application.Identity;

public interface ICurrentUser
{
    public Guid? UserId { get; }

    public string? Email { get; }

    public bool IsAdmin { get; }

    public bool EmailVerified { get; }
}
