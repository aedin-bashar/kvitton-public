using Microsoft.AspNetCore.Identity;

namespace Kvitton.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public DateTimeOffset? PasswordChangedAtUtc { get; set; }

    public DateTimeOffset? LastAuthenticatorUseUtc { get; set; }

    public ApplicationUser()
    {
    }

    public ApplicationUser(string userName)
        : base(userName)
    {
    }
}
