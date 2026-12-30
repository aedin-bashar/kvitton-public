using Kvitton.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace Kvitton.Infrastructure.Tests.Identity;

public class IdentityModelTests
{
    [Fact]
    public void ApplicationUser_is_an_identity_user_keyed_by_guid()
    {
        Assert.Equal(typeof(IdentityUser<Guid>), typeof(ApplicationUser).BaseType);
        Assert.Equal(typeof(Guid), new ApplicationUser().Id.GetType());
    }

    [Fact]
    public void ApplicationRole_is_an_identity_role_keyed_by_guid()
    {
        Assert.Equal(typeof(IdentityRole<Guid>), typeof(ApplicationRole).BaseType);
        Assert.Equal(typeof(Guid), new ApplicationRole().Id.GetType());
    }

    [Fact]
    public void Constructors_set_the_name_that_identity_looks_up_by()
    {
        Assert.Equal("someone@example.com", new ApplicationUser("someone@example.com").UserName);
        Assert.Equal("Admin", new ApplicationRole("Admin").Name);
    }
}
