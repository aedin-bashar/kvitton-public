using System.Net;
using Kvitton.Api.Endpoints;
using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Kvitton.Api.Tests.Endpoints;

public class LoginEndpointTests
{
    private static readonly Guid UserId = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private sealed record Harness(
        StubIdentityService Identity,
        StubAccessTokenIssuer AccessTokens,
        StubRefreshTokenService RefreshTokens,
        DefaultHttpContext HttpContext)
    {
        public string? SetCookieHeader => HttpContext.Response.Headers.SetCookie.FirstOrDefault();
    }

    private static Harness SignedInAs(params string[] roles)
    {
        var context = new DefaultHttpContext();

        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
        context.Request.Headers.UserAgent = "Mozilla/5.0 (Test Runner)";

        return new Harness(
            new StubIdentityService
            {
                PasswordSignInResult = PasswordSignInResult.Success(UserId, emailVerified: true),
                Roles = roles,
            },
            new StubAccessTokenIssuer(),
            new StubRefreshTokenService(),
            context);
    }

    private static Task<IResult> LoginAsync(Harness harness, LoginRequest request) =>
        AuthEndpoints.LoginAsync(
            request,
            harness.Identity,
            harness.AccessTokens,
            harness.RefreshTokens,
            harness.HttpContext,
            CancellationToken.None);

    private static string? ErrorCodeOf(Microsoft.AspNetCore.Mvc.ProblemDetails details) =>
        details.Extensions.TryGetValue("errorCode", out var code) ? code as string : null;

    [Fact]
    public async Task A_correct_password_returns_an_access_token_and_the_users_roles()
    {
        var harness = SignedInAs(KvittonRoles.User);

        var result = await LoginAsync(harness, new LoginRequest("someone@example.com", "Str0ngPassword"));

        var ok = Assert.IsType<Ok<LoginResponse>>(result);

        Assert.Equal("access-token-value", ok.Value!.AccessToken);
        Assert.Equal(UserId, ok.Value.UserId);
        Assert.Equal("someone@example.com", ok.Value.Email);
        Assert.Equal([KvittonRoles.User], ok.Value.Roles);

        Assert.Equal([KvittonRoles.User], harness.AccessTokens.IssuedRoles);
    }

    [Fact]
    public async Task Remember_me_issues_a_persistent_cookie_with_an_expiry()
    {
        var harness = SignedInAs();

        await LoginAsync(harness, new LoginRequest("someone@example.com", "Str0ngPassword", RememberMe: true));

        Assert.True(harness.RefreshTokens.IssuedPersistent);

        var cookie = harness.SetCookieHeader;

        Assert.NotNull(cookie);
        Assert.Contains("kvitton_refresh_token=refresh-token-value", cookie, StringComparison.Ordinal);

        Assert.Contains("expires=", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Without_remember_me_the_cookie_is_a_session_cookie()
    {
        var harness = SignedInAs();

        await LoginAsync(harness, new LoginRequest("someone@example.com", "Str0ngPassword"));

        Assert.False(harness.RefreshTokens.IssuedPersistent);

        var cookie = harness.SetCookieHeader;

        Assert.NotNull(cookie);

        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("max-age=", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_cookie_carries_every_protection_the_spec_requires()
    {
        var harness = SignedInAs();

        await LoginAsync(harness, new LoginRequest("someone@example.com", "Str0ngPassword"));

        var cookie = harness.SetCookieHeader;

        Assert.NotNull(cookie);

        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_session_records_where_it_came_from()
    {
        var harness = SignedInAs();

        await LoginAsync(harness, new LoginRequest("someone@example.com", "Str0ngPassword"));

        Assert.Equal("203.0.113.7", harness.RefreshTokens.IssuedIp);
        Assert.Equal("Mozilla/5.0 (Test Runner)", harness.RefreshTokens.IssuedDeviceLabel);
    }

    [Fact]
    public async Task A_wrong_password_is_401_and_mints_nothing()
    {
        var harness = SignedInAs() with { };
        harness.Identity.PasswordSignInResult = PasswordSignInResult.InvalidCredentials();

        var result = await LoginAsync(harness, new LoginRequest("someone@example.com", "wrong"));

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);
        Assert.Equal("auth.invalid_credentials", ErrorCodeOf(problem.ProblemDetails));

        Assert.False(harness.RefreshTokens.WasCalled);
        Assert.Null(harness.SetCookieHeader);
    }

    [Fact]
    public async Task A_locked_account_is_403_with_its_own_code()
    {
        var harness = SignedInAs();
        harness.Identity.PasswordSignInResult = PasswordSignInResult.LockedOut();

        var result = await LoginAsync(harness, new LoginRequest("someone@example.com", "Str0ngPassword"));

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
        Assert.Equal("auth.account_locked", ErrorCodeOf(problem.ProblemDetails));
        Assert.False(harness.RefreshTokens.WasCalled);
    }

    [Fact]
    public async Task An_unverified_email_is_403_with_its_own_code()
    {
        var harness = SignedInAs();
        harness.Identity.PasswordSignInResult = PasswordSignInResult.EmailNotConfirmed();

        var result = await LoginAsync(harness, new LoginRequest("someone@example.com", "Str0ngPassword"));

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
        Assert.Equal("auth.email_not_verified", ErrorCodeOf(problem.ProblemDetails));
    }

    [Theory]
    [InlineData("", "Str0ngPassword")]
    [InlineData("   ", "Str0ngPassword")]
    [InlineData("someone@example.com", "")]
    public async Task A_missing_field_is_rejected_without_counting_as_an_attempt(string email, string password)
    {
        var harness = SignedInAs();

        var result = await LoginAsync(harness, new LoginRequest(email, password));

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);

        Assert.Empty(harness.Identity.CheckedEmails);
    }

    [Fact]
    public async Task The_email_is_trimmed_before_the_password_is_checked()
    {
        var harness = SignedInAs();

        await LoginAsync(harness, new LoginRequest("  someone@example.com  ", "Str0ngPassword"));

        Assert.Equal(["someone@example.com"], harness.Identity.CheckedEmails);
    }
}
