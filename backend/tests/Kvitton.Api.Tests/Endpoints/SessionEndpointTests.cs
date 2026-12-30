using System.Net;
using Kvitton.Api.Endpoints;
using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kvitton.Api.Tests.Endpoints;

public class SessionEndpointTests
{
    private static readonly Guid UserId = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private static readonly Guid OtherUserId = Guid.Parse("1b4e28ba-2fa1-11d2-883f-0016d3cca427");

    private const string PresentedToken = "the-cookie-value";

    private sealed record Harness(
        StubCurrentUser CurrentUser,
        StubRefreshTokenService RefreshTokens,
        DefaultHttpContext HttpContext)
    {
        public string? SetCookieHeader => HttpContext.Response.Headers.SetCookie.FirstOrDefault();
    }

    private static Harness SignedIn(string? cookieValue = PresentedToken, Guid? userId = null)
    {
        var context = new DefaultHttpContext();

        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
        context.Request.Headers.UserAgent = "Mozilla/5.0 (Test Runner)";

        if (cookieValue is not null)
        {
            context.Request.Headers.Cookie = $"{RefreshTokenCookie.Name}={cookieValue}";
        }

        return new Harness(
            new StubCurrentUser { UserId = userId ?? UserId },
            new StubRefreshTokenService(),
            context);
    }

    private static Task<IResult> LogoutAsync(Harness harness) =>
        AuthEndpoints.LogoutAsync(
            harness.RefreshTokens,
            harness.HttpContext,
            NullLoggerFactory.Instance,
            CancellationToken.None);

    private static Task<IResult> ListAsync(Harness harness) =>
        AuthEndpoints.GetSessionsAsync(
            harness.CurrentUser,
            harness.RefreshTokens,
            harness.HttpContext,
            CancellationToken.None);

    private static Task<IResult> RevokeAsync(Harness harness, Guid sessionId) =>
        AuthEndpoints.RevokeSessionAsync(
            sessionId,
            harness.CurrentUser,
            harness.RefreshTokens,
            harness.HttpContext,
            NullLoggerFactory.Instance,
            CancellationToken.None);

    private static RefreshTokenSession Session(
        Guid id,
        DateTimeOffset lastActive,
        bool isCurrent = false) =>
        new(
            id,
            "Mozilla/5.0 (Test Runner)",
            "203.0.113.9",
            lastActive,
            lastActive.AddDays(30),
            IsPersistent: true,
            isCurrent);

    private static void AssertCookieCleared(Harness harness)
    {
        var cookie = harness.SetCookieHeader;

        Assert.NotNull(cookie);
        Assert.Contains($"{RefreshTokenCookie.Name}=;", cookie, StringComparison.Ordinal);
        Assert.Contains("expires=Thu, 01 Jan 1970", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"path={RefreshTokenCookie.Path}", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Logout_revokes_the_presented_token_and_clears_the_cookie()
    {
        var harness = SignedIn();
        harness.RefreshTokens.RevocationResult = new SessionRevocationResult(1, true);

        var result = await LogoutAsync(harness);

        Assert.IsType<NoContent>(result);
        Assert.Equal([PresentedToken], harness.RefreshTokens.RevokedTokens);

        AssertCookieCleared(harness);
    }

    [Fact]
    public async Task Logout_without_a_cookie_still_succeeds_and_asks_for_no_revocation()
    {
        var harness = SignedIn(cookieValue: null);

        var result = await LogoutAsync(harness);

        Assert.IsType<NoContent>(result);
        Assert.Empty(harness.RefreshTokens.RevokedTokens);

        AssertCookieCleared(harness);
    }

    [Fact]
    public async Task Logout_of_a_session_that_is_already_gone_is_still_no_content()
    {
        var harness = SignedIn();
        harness.RefreshTokens.RevocationResult = SessionRevocationResult.Nothing;

        Assert.IsType<NoContent>(await LogoutAsync(harness));

        AssertCookieCleared(harness);
    }

    [Fact]
    public async Task Logout_does_not_need_a_signed_in_caller()
    {
        var harness = SignedIn();
        harness.CurrentUser.UserId = null;
        harness.RefreshTokens.RevocationResult = new SessionRevocationResult(1, true);

        Assert.IsType<NoContent>(await LogoutAsync(harness));
        Assert.Equal([PresentedToken], harness.RefreshTokens.RevokedTokens);
    }

    [Fact]
    public async Task The_sessions_list_is_read_for_the_token_holder_and_maps_every_field()
    {
        var harness = SignedIn();
        var lastActive = new DateTimeOffset(2026, 7, 30, 9, 12, 0, TimeSpan.Zero);
        var sessionId = Guid.Parse("2c5ea4c0-4067-11e9-8bad-9b1deb4d3b7d");

        harness.RefreshTokens.Sessions = [Session(sessionId, lastActive, isCurrent: true)];

        var result = await ListAsync(harness);

        var ok = Assert.IsType<Ok<IReadOnlyList<SessionResponse>>>(result);
        var session = Assert.Single(ok.Value!);

        Assert.Equal(sessionId, session.Id);
        Assert.Equal("Mozilla/5.0 (Test Runner)", session.DeviceLabel);
        Assert.Equal("203.0.113.9", session.IpAddress);
        Assert.Equal(lastActive, session.LastActiveAtUtc);
        Assert.Equal(lastActive.AddDays(30), session.ExpiresAtUtc);
        Assert.True(session.IsCurrent);

        Assert.Equal(UserId, harness.RefreshTokens.ListedUserId);
    }

    [Fact]
    public async Task The_sessions_list_passes_the_cookie_so_the_current_session_can_be_marked()
    {
        var harness = SignedIn();

        await ListAsync(harness);

        Assert.Equal(PresentedToken, harness.RefreshTokens.ListedPresentedToken);
    }

    [Fact]
    public async Task The_sessions_list_works_with_no_cookie_at_all()
    {
        var harness = SignedIn(cookieValue: null);
        harness.RefreshTokens.Sessions =
            [Session(Guid.NewGuid(), new DateTimeOffset(2026, 7, 30, 9, 12, 0, TimeSpan.Zero))];

        var result = await ListAsync(harness);

        Assert.Single(Assert.IsType<Ok<IReadOnlyList<SessionResponse>>>(result).Value!);
        Assert.Null(harness.RefreshTokens.ListedPresentedToken);
    }

    [Fact]
    public async Task The_sessions_list_preserves_the_order_it_was_given()
    {
        var harness = SignedIn();
        var current = Guid.Parse("2c5ea4c0-4067-11e9-8bad-9b1deb4d3b7d");
        var older = Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301");

        harness.RefreshTokens.Sessions =
        [
            Session(current, new DateTimeOffset(2026, 7, 30, 9, 12, 0, TimeSpan.Zero), isCurrent: true),
            Session(older, new DateTimeOffset(2026, 7, 29, 21, 14, 0, TimeSpan.Zero)),
        ];

        var result = await ListAsync(harness);
        var sessions = Assert.IsType<Ok<IReadOnlyList<SessionResponse>>>(result).Value!;

        Assert.Equal([current, older], sessions.Select(session => session.Id));
    }

    [Fact]
    public async Task An_unidentifiable_caller_cannot_list_sessions()
    {
        var harness = SignedIn();
        harness.CurrentUser.UserId = null;

        var result = await ListAsync(harness);

        Assert.Equal(
            StatusCodes.Status401Unauthorized,
            Assert.IsType<ProblemHttpResult>(result).StatusCode);

        Assert.False(harness.RefreshTokens.SessionsWereListed);
    }

    [Fact]
    public async Task Revoking_another_session_keeps_the_callers_own_cookie()
    {
        var harness = SignedIn();
        var sessionId = Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301");

        harness.RefreshTokens.RevocationResult = new SessionRevocationResult(1, false);

        var result = await RevokeAsync(harness, sessionId);

        Assert.IsType<NoContent>(result);
        Assert.Equal([(UserId, sessionId, PresentedToken)], harness.RefreshTokens.RevokedSessions);

        Assert.Null(harness.SetCookieHeader);
    }

    [Fact]
    public async Task Revoking_your_own_current_session_clears_the_cookie()
    {
        var harness = SignedIn();
        harness.RefreshTokens.RevocationResult = new SessionRevocationResult(1, true);

        var result = await RevokeAsync(harness, Guid.NewGuid());

        Assert.IsType<NoContent>(result);

        AssertCookieCleared(harness);
    }

    [Fact]
    public async Task Revoking_a_session_that_is_not_there_is_no_content_and_says_nothing_more()
    {
        var harness = SignedIn();
        harness.RefreshTokens.RevocationResult = SessionRevocationResult.Nothing;

        var result = await RevokeAsync(harness, Guid.NewGuid());

        Assert.IsType<NoContent>(result);
        Assert.Null(harness.SetCookieHeader);
    }

    [Fact]
    public async Task Revocation_is_scoped_to_the_caller_from_the_token()
    {
        var harness = SignedIn(userId: OtherUserId);
        var sessionId = Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301");

        await RevokeAsync(harness, sessionId);

        Assert.Equal([(OtherUserId, sessionId, PresentedToken)], harness.RefreshTokens.RevokedSessions);
    }

    [Fact]
    public async Task An_unidentifiable_caller_cannot_revoke_anything()
    {
        var harness = SignedIn();
        harness.CurrentUser.UserId = null;

        var result = await RevokeAsync(harness, Guid.NewGuid());

        Assert.Equal(
            StatusCodes.Status401Unauthorized,
            Assert.IsType<ProblemHttpResult>(result).StatusCode);

        Assert.Empty(harness.RefreshTokens.RevokedSessions);
    }
}
