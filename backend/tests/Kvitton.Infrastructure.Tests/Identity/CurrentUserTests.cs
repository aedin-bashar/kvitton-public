using System.Security.Claims;
using Kvitton.Application.Identity;
using Kvitton.Infrastructure.Identity;
using Microsoft.AspNetCore.Http;

namespace Kvitton.Infrastructure.Tests.Identity;

public class CurrentUserTests
{
    private static readonly Guid SomeUserId = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private static CurrentUser For(ClaimsPrincipal? principal)
    {
        var accessor = new HttpContextAccessor();

        if (principal is not null)
        {
            accessor.HttpContext = new DefaultHttpContext { User = principal };
        }

        return new CurrentUser(accessor);
    }

    private static ClaimsPrincipal Authenticated(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, authenticationType: "Test", ClaimTypes.Name, ClaimTypes.Role));

    [Fact]
    public void Outside_a_request_there_is_no_user()
    {
        var currentUser = For(principal: null);

        Assert.Null(currentUser.UserId);
        Assert.Null(currentUser.Email);
        Assert.False(currentUser.IsAdmin);
    }

    [Fact]
    public void An_anonymous_request_has_no_user()
    {
        var currentUser = For(new ClaimsPrincipal(new ClaimsIdentity()));

        Assert.Null(currentUser.UserId);
        Assert.Null(currentUser.Email);
        Assert.False(currentUser.IsAdmin);
    }

    [Fact]
    public void Unauthenticated_claims_are_ignored_even_when_they_look_complete()
    {
        var currentUser = For(new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, SomeUserId.ToString()),
            new Claim(ClaimTypes.Role, KvittonRoles.Admin),
        ])));

        Assert.Null(currentUser.UserId);
        Assert.False(currentUser.IsAdmin);
    }

    [Fact]
    public void An_authenticated_request_exposes_the_id_email_and_role()
    {
        var currentUser = For(Authenticated(
            new Claim(ClaimTypes.NameIdentifier, SomeUserId.ToString()),
            new Claim(ClaimTypes.Email, "someone@example.com"),
            new Claim(ClaimTypes.Role, KvittonRoles.User)));

        Assert.Equal(SomeUserId, currentUser.UserId);
        Assert.Equal("someone@example.com", currentUser.Email);
        Assert.False(currentUser.IsAdmin);
    }

    [Fact]
    public void The_admin_role_is_recognised()
    {
        var currentUser = For(Authenticated(
            new Claim(ClaimTypes.NameIdentifier, SomeUserId.ToString()),
            new Claim(ClaimTypes.Role, KvittonRoles.Admin)));

        Assert.True(currentUser.IsAdmin);
    }

    [Fact]
    public void The_short_jwt_claim_names_work_too()
    {
        var currentUser = For(Authenticated(
            new Claim("sub", SomeUserId.ToString()),
            new Claim("email", "someone@example.com")));

        Assert.Equal(SomeUserId, currentUser.UserId);
        Assert.Equal("someone@example.com", currentUser.Email);
    }

    [Fact]
    public void An_unusable_id_claim_reads_as_anonymous()
    {
        var currentUser = For(Authenticated(new Claim(ClaimTypes.NameIdentifier, "not-a-guid")));

        Assert.Null(currentUser.UserId);
    }
}
