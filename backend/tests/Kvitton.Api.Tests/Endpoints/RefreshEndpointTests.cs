using System.Net;
using Kvitton.Api.Endpoints;
using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kvitton.Api.Tests.Endpoints;

public class RefreshEndpointTests
{
    private static readonly Guid UserId = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private const string PresentedToken = "the-cookie-value";

    private sealed record Harness(
        StubIdentityService Identity,
        StubAccessTokenIssuer AccessTokens,
        StubRefreshTokenService RefreshTokens,
        DefaultHttpContext HttpContext)
    {
        public string? SetCookieHeader => HttpContext.Response.Headers.SetCookie.FirstOrDefault();
    }

    private static Harness Presenting(string? cookieValue = PresentedToken)
    {
        var context = new DefaultHttpContext();

        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
        context.Request.Headers.UserAgent = "Mozilla/5.0 (Test Runner)";

        if (cookieValue is not null)
        {
            context.Request.Headers.Cookie = $"{RefreshTokenCookie.Name}={cookieValue}";
        }

        return new Harness(
            new StubIdentityService
            {
                Account = new AccountSummary(
                    UserId,
                    "someone@example.com",
                    [KvittonRoles.User],
                    EmailVerified: true),
            },
            new StubAccessTokenIssuer(),
            new StubRefreshTokenService(),
            context);
    }

    private static IssuedRefreshToken Replacement(bool isPersistent = false) =>
        new("rotated-token-value", new DateTimeOffset(2026, 8, 28, 12, 0, 0, TimeSpan.Zero), isPersistent);

    private static Task<IResult> RefreshAsync(Harness harness) =>
        AuthEndpoints.RefreshAsync(
            harness.Identity,
            harness.AccessTokens,
            harness.RefreshTokens,
            harness.HttpContext,
            NullLoggerFactory.Instance,
            CancellationToken.None);

    private static string? ErrorCodeOf(Microsoft.AspNetCore.Mvc.ProblemDetails details) =>
        details.Extensions.TryGetValue("errorCode", out var code) ? code as string : null;

    private static void AssertCookieCleared(Harness harness)
    {
        var cookie = harness.SetCookieHeader;

        Assert.NotNull(cookie);
        Assert.Contains($"{RefreshTokenCookie.Name}=;", cookie, StringComparison.Ordinal);
        Assert.Contains("expires=Thu, 01 Jan 1970", cookie, StringComparison.OrdinalIgnoreCase);

        Assert.Contains($"path={RefreshTokenCookie.Path}", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_live_token_is_exchanged_for_a_new_access_token_and_a_new_cookie()
    {
        var harness = Presenting();
        harness.RefreshTokens.RotationResult =
            RefreshTokenRotationResult.Success(UserId, Replacement());

        var result = await RefreshAsync(harness);

        var ok = Assert.IsType<Ok<LoginResponse>>(result);

        Assert.Equal("access-token-value", ok.Value!.AccessToken);
        Assert.Equal(UserId, ok.Value.UserId);
        Assert.Equal("someone@example.com", ok.Value.Email);
        Assert.Equal([KvittonRoles.User], ok.Value.Roles);

        Assert.Equal([KvittonRoles.User], harness.AccessTokens.IssuedRoles);

        var cookie = harness.SetCookieHeader;

        Assert.NotNull(cookie);
        Assert.Contains("kvitton_refresh_token=rotated-token-value", cookie, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_cookie_value_is_what_gets_rotated_and_the_caller_is_recorded()
    {
        var harness = Presenting();
        harness.RefreshTokens.RotationResult =
            RefreshTokenRotationResult.Success(UserId, Replacement());

        await RefreshAsync(harness);

        Assert.Equal([PresentedToken], harness.RefreshTokens.RotatedTokens);

        Assert.Equal("203.0.113.9", harness.RefreshTokens.RotatedIp);
        Assert.Equal("Mozilla/5.0 (Test Runner)", harness.RefreshTokens.RotatedDeviceLabel);
    }

    [Fact]
    public async Task Remember_me_survives_the_rotation()
    {
        var harness = Presenting();
        harness.RefreshTokens.RotationResult =
            RefreshTokenRotationResult.Success(UserId, Replacement(isPersistent: true));

        await RefreshAsync(harness);

        Assert.Contains("expires=", harness.SetCookieHeader!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_rotation_that_is_not_persistent_keeps_a_session_cookie()
    {
        var harness = Presenting();
        harness.RefreshTokens.RotationResult =
            RefreshTokenRotationResult.Success(UserId, Replacement(isPersistent: false));

        await RefreshAsync(harness);

        Assert.DoesNotContain("expires=", harness.SetCookieHeader!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("max-age=", harness.SetCookieHeader!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task No_cookie_is_401_and_nothing_is_rotated()
    {
        var harness = Presenting(cookieValue: null);

        var result = await RefreshAsync(harness);

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);
        Assert.Equal("auth.invalid_credentials", ErrorCodeOf(problem.ProblemDetails));

        Assert.Empty(harness.RefreshTokens.RotatedTokens);
    }

    [Fact]
    public async Task An_empty_cookie_is_treated_as_no_cookie()
    {
        var harness = Presenting(cookieValue: string.Empty);

        var result = await RefreshAsync(harness);

        Assert.Equal(
            StatusCodes.Status401Unauthorized,
            Assert.IsType<ProblemHttpResult>(result).StatusCode);

        Assert.Empty(harness.RefreshTokens.RotatedTokens);
    }

    [Fact]
    public async Task A_reused_token_is_401_with_its_own_code_and_the_cookie_is_cleared()
    {
        var harness = Presenting();
        harness.RefreshTokens.RotationResult =
            RefreshTokenRotationResult.Reused(UserId, revokedTokenCount: 3);

        var result = await RefreshAsync(harness);

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);

        Assert.Equal("auth.refresh_token_reused", ErrorCodeOf(problem.ProblemDetails));

        AssertCookieCleared(harness);
    }

    [Fact]
    public async Task An_expired_token_is_401_token_expired_and_the_cookie_is_cleared()
    {
        var harness = Presenting();
        harness.RefreshTokens.RotationResult = RefreshTokenRotationResult.Expired(UserId);

        var result = await RefreshAsync(harness);

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);
        Assert.Equal("auth.token_expired", ErrorCodeOf(problem.ProblemDetails));

        AssertCookieCleared(harness);
    }

    [Fact]
    public async Task An_unknown_token_is_401_invalid_credentials_and_the_cookie_is_cleared()
    {
        var harness = Presenting();
        harness.RefreshTokens.RotationResult = RefreshTokenRotationResult.NotFound();

        var result = await RefreshAsync(harness);

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);
        Assert.Equal("auth.invalid_credentials", ErrorCodeOf(problem.ProblemDetails));

        AssertCookieCleared(harness);
    }

    [Fact]
    public async Task No_failed_refresh_mints_an_access_token()
    {
        foreach (var outcome in new[]
        {
            RefreshTokenRotationResult.NotFound(),
            RefreshTokenRotationResult.Expired(UserId),
            RefreshTokenRotationResult.Reused(UserId, 1),
        })
        {
            var harness = Presenting();
            harness.RefreshTokens.RotationResult = outcome;

            await RefreshAsync(harness);

            Assert.Null(harness.AccessTokens.IssuedRoles);
        }
    }

    [Fact]
    public async Task A_rotation_for_an_account_that_no_longer_exists_is_401()
    {
        var harness = Presenting();
        harness.Identity.Account = null;
        harness.RefreshTokens.RotationResult =
            RefreshTokenRotationResult.Success(UserId, Replacement());

        var result = await RefreshAsync(harness);

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);
        Assert.Equal("auth.invalid_credentials", ErrorCodeOf(problem.ProblemDetails));

        AssertCookieCleared(harness);
        Assert.Null(harness.AccessTokens.IssuedRoles);
    }
}
