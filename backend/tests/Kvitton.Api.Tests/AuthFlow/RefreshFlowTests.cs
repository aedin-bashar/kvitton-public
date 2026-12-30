using System.Net;

namespace Kvitton.Api.Tests.AuthFlow;

public class RefreshFlowTests
{
    private const string Email = "rotation@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task A_live_cookie_is_exchanged_for_a_new_session_and_a_new_cookie()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        var before = api.RefreshCookie;

        using var response = await api.PostAsync("/api/auth/refresh");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(userId, document.RootElement.GetProperty("userId").GetGuid());
        Assert.Equal(Email, document.RootElement.GetProperty("email").GetString());
        Assert.NotEmpty(document.RootElement.GetProperty("accessToken").GetString()!);

        Assert.NotNull(api.RefreshCookie);
        Assert.NotEqual(before, api.RefreshCookie);

        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(userId));
    }

    [Fact]
    public async Task The_new_access_token_works_and_the_session_survives_repeated_rotation()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        for (var rotation = 0; rotation < 3; rotation++)
        {
            using var refreshed = await api.PostAsync("/api/auth/refresh");

            Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);

            using var document = await AuthApiHarness.ReadJsonAsync(refreshed);

            api.AccessToken = document.RootElement.GetProperty("accessToken").GetString();
        }

        using var sessions = await api.GetAsync("/api/auth/sessions");

        Assert.Equal(HttpStatusCode.OK, sessions.StatusCode);

        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(userId));
        Assert.Single((await AuthApiHarness.ReadJsonAsync(sessions)).RootElement.EnumerateArray());
    }

    [Fact]
    public async Task Remember_me_survives_the_rotation_in_both_directions()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        (await api.PostAsync("/api/auth/login", new { email = Email, password = Password, rememberMe = true }))
            .Dispose();

        using (var persistent = await api.PostAsync("/api/auth/refresh"))
        {
            Assert.Contains(
                "expires=",
                Assert.Single(persistent.Headers.GetValues("Set-Cookie")),
                StringComparison.OrdinalIgnoreCase);
        }

        await using var second = await AuthApiHarness.StartAsync();

        await second.RegisterAsync(Email, Password);

        (await second.PostAsync("/api/auth/login", new { email = Email, password = Password, rememberMe = false }))
            .Dispose();

        using var session = await second.PostAsync("/api/auth/refresh");

        Assert.DoesNotContain(
            "expires=",
            Assert.Single(session.Headers.GetValues("Set-Cookie")),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Replaying_a_rotated_cookie_is_reported_as_reuse_and_kills_the_family()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        var stolen = api.RefreshCookie!;

        for (var rotation = 0; rotation < 3; rotation++)
        {
            (await api.PostAsync("/api/auth/refresh")).Dispose();
        }

        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(userId));

        using var replayed = await ReplayAsync(api, stolen);

        Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);

        Assert.Equal("auth.refresh_token_reused", await AuthApiHarness.ErrorCodeAsync(replayed));

        Assert.Equal(0, api.RefreshTokens.LiveSessionCount(userId));
    }

    [Fact]
    public async Task After_a_reuse_the_browser_holding_the_live_token_is_signed_out()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        var stolen = api.RefreshCookie!;

        (await api.PostAsync("/api/auth/refresh")).Dispose();

        (await ReplayAsync(api, stolen)).Dispose();

        using var response = await api.PostAsync("/api/auth/refresh");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.refresh_token_reused", await AuthApiHarness.ErrorCodeAsync(response));

        Assert.Null(api.RefreshCookie);
    }

    [Fact]
    public async Task A_theft_kills_one_family_and_not_the_account()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Email, Password);

        (await api.LoginAsync(Email, Password)).Dispose();
        var laptop = api.RefreshCookie!;

        (await api.PostAsync("/api/auth/refresh")).Dispose();

        (await api.LoginAsync(Email, Password)).Dispose();
        var phone = api.RefreshCookie!;

        Assert.Equal(2, api.RefreshTokens.LiveSessionCount(userId));

        (await ReplayAsync(api, laptop)).Dispose();

        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(userId));

        using var stillWorking = await ReplayAsync(api, phone);

        Assert.Equal(HttpStatusCode.OK, stillWorking.StatusCode);
    }

    [Fact]
    public async Task An_expired_cookie_says_expired_and_stays_expired()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        var expiring = api.RefreshCookie!;

        api.RefreshTokens.ExpireEverySession();

        using (var first = await ReplayAsync(api, expiring))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
            Assert.Equal("auth.token_expired", await AuthApiHarness.ErrorCodeAsync(first));
        }

        using var second = await ReplayAsync(api, expiring);

        Assert.Equal("auth.token_expired", await AuthApiHarness.ErrorCodeAsync(second));
    }

    [Fact]
    public async Task No_cookie_is_an_ordinary_401_and_costs_nothing()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync("/api/auth/refresh");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        Assert.Equal("auth.invalid_credentials", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_unknown_cookie_is_refused_and_the_browser_is_made_to_drop_it()
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.PlantRefreshCookie("a-token-this-server-never-issued");

        Assert.NotNull(api.RefreshCookie);

        using var response = await api.PostAsync("/api/auth/refresh");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.invalid_credentials", await AuthApiHarness.ErrorCodeAsync(response));

        Assert.Null(api.RefreshCookie);
    }

    [Fact]
    public async Task Refresh_is_anonymous_and_works_with_an_expired_bearer_token_attached()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        api.AccessToken = "not-a-token-at-all";

        using var response = await api.PostAsync("/api/auth/refresh");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Refreshing_picks_up_an_address_verified_since_the_token_was_issued()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        var link = api.VerificationEmails.LatestLinkFor(Email)!.Value;

        (await api.PostAsync("/api/auth/verify-email", new { userId = link.UserId, token = link.Token }))
            .Dispose();

        using var refreshed = await api.PostAsync("/api/auth/refresh");

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);

        Assert.True(api.Accounts.Find(Email)!.EmailVerified);
    }

    private static async Task<HttpResponseMessage> ReplayAsync(AuthApiHarness api, string cookieValue)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri("/api/auth/refresh", UriKind.Relative));

        request.Headers.Add("Cookie", $"{AuthApiHarness.RefreshCookieName}={cookieValue}");

        return await api.ClientWithoutCookies.SendAsync(request);
    }
}
