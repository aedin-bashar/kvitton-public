using Kvitton.Infrastructure.Identity;

namespace Kvitton.Infrastructure.Tests.Identity;

public class RefreshTokenSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 30, 9, 12, 0, TimeSpan.Zero);

    private static Guid Token(int number) =>
        new($"00000000-0000-0000-0000-{number:D12}");

    private static LiveRefreshToken Live(
        int number,
        string tokenValue,
        DateTimeOffset createdAt,
        string? deviceLabel = "Windows · Chrome",
        bool isPersistent = true) =>
        new(
            Token(number),
            RefreshTokenService.Hash(tokenValue),
            deviceLabel,
            "203.0.113.9",
            createdAt,
            createdAt.AddDays(30),
            isPersistent);

    [Fact]
    public void No_tokens_is_no_sessions()
    {
        Assert.Empty(RefreshTokenService.Describe([], RefreshTokenService.Hash("anything")));
    }

    [Fact]
    public void The_token_matching_the_presented_cookie_is_the_current_session()
    {
        var sessions = RefreshTokenService.Describe(
            [
                Live(1, "phone-token", Now),
                Live(2, "laptop-token", Now.AddHours(-12)),
            ],
            RefreshTokenService.Hash("laptop-token"));

        Assert.Equal(Token(2), sessions.Single(session => session.IsCurrent).SessionId);
        Assert.Single(sessions, session => !session.IsCurrent);
    }

    [Fact]
    public void The_current_session_comes_first_even_when_it_is_the_least_recent()
    {
        var sessions = RefreshTokenService.Describe(
            [
                Live(1, "phone-token", Now),
                Live(2, "laptop-token", Now.AddDays(-3)),
                Live(3, "desktop-token", Now.AddHours(-2)),
            ],
            RefreshTokenService.Hash("laptop-token"));

        Assert.Equal([Token(2), Token(1), Token(3)], sessions.Select(session => session.SessionId));
    }

    [Fact]
    public void With_no_cookie_no_session_is_current()
    {
        var sessions = RefreshTokenService.Describe(
            [Live(1, "phone-token", Now), Live(2, "laptop-token", Now.AddHours(-12))],
            presentedHash: null);

        Assert.All(sessions, session => Assert.False(session.IsCurrent));
        Assert.Equal([Token(1), Token(2)], sessions.Select(session => session.SessionId));
    }

    [Fact]
    public void A_cookie_that_matches_nothing_marks_nothing()
    {
        var sessions = RefreshTokenService.Describe(
            [Live(1, "phone-token", Now)],
            RefreshTokenService.Hash("a-token-that-was-rotated-away"));

        Assert.False(Assert.Single(sessions).IsCurrent);
    }

    [Fact]
    public void Every_field_the_view_shows_is_carried_through()
    {
        var session = Assert.Single(RefreshTokenService.Describe(
            [Live(1, "phone-token", Now, deviceLabel: "iPhone 15 · Safari")],
            RefreshTokenService.Hash("phone-token")));

        Assert.Equal(Token(1), session.SessionId);
        Assert.Equal("iPhone 15 · Safari", session.DeviceLabel);
        Assert.Equal("203.0.113.9", session.CreatedByIp);

        Assert.Equal(Now, session.LastActiveAtUtc);
        Assert.Equal(Now.AddDays(30), session.ExpiresAtUtc);
        Assert.True(session.IsPersistent);
        Assert.True(session.IsCurrent);
    }

    [Fact]
    public void A_device_that_sent_no_user_agent_keeps_a_null_label()
    {
        var session = Assert.Single(RefreshTokenService.Describe(
            [Live(1, "phone-token", Now, deviceLabel: null, isPersistent: false)],
            presentedHash: null));

        Assert.Null(session.DeviceLabel);
        Assert.False(session.IsPersistent);
    }
}
