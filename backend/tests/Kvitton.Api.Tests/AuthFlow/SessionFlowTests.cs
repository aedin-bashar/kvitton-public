using System.Net;

namespace Kvitton.Api.Tests.AuthFlow;

public class SessionFlowTests
{
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task Two_devices_are_two_sessions_and_the_asking_one_is_marked()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync("tvaenheter@example.com", Password);

        (await api.LoginAsync("tvaenheter@example.com", Password)).Dispose();
        (await api.LoginAsync("tvaenheter@example.com", Password)).Dispose();

        using var response = await api.GetAsync("/api/auth/sessions");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var sessions = document.RootElement.EnumerateArray().ToList();

        Assert.Equal(2, sessions.Count);
        Assert.Equal(2, api.RefreshTokens.LiveSessionCount(userId));

        Assert.True(sessions[0].GetProperty("isCurrent").GetBoolean());
        Assert.False(sessions[1].GetProperty("isCurrent").GetBoolean());
    }

    [Fact]
    public async Task A_stolen_refresh_cookie_cannot_enumerate_the_other_devices()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync("bara.kaka@example.com", Password);
        (await api.LoginAsync("bara.kaka@example.com", Password)).Dispose();

        api.AccessToken = null;

        using var response = await api.GetAsync("/api/auth/sessions");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logging_out_others_blocks_their_existing_access_tokens_and_preserves_this_device()
    {
        await using var api = await AuthApiHarness.StartAsync();
        const string address = "logout-others@example.test";
        await api.RegisterAsync(address, Password);
        (await api.LoginAsync(address, Password)).Dispose();
        var first = api.AccessToken;
        (await api.LoginAsync(address, Password)).Dispose();

        using var response = await api.PostAsync("/api/auth/logout-others");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var current = await api.GetAsync("/api/auth/sessions");
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        api.AccessToken = first;
        using var old = await api.GetAsync("/api/auth/sessions");
        Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
    }

    [Fact]
    public async Task Revoking_a_session_ends_that_one_and_leaves_the_other_working()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync("tvadevices@example.com", Password);

        (await api.LoginAsync("tvadevices@example.com", Password)).Dispose();
        var firstDevice = api.RefreshCookie!;

        (await api.LoginAsync("tvadevices@example.com", Password)).Dispose();

        var other = await OtherSessionIdAsync(api);

        using var revoked = await api.DeleteAsync($"/api/auth/sessions/{other}");

        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(userId));

        Assert.NotNull(api.RefreshCookie);

        using var stillMine = await api.PostAsync("/api/auth/refresh");

        Assert.Equal(HttpStatusCode.OK, stillMine.StatusCode);

        using var deadDevice = await ReplayAsync(api, firstDevice);

        Assert.Equal(HttpStatusCode.Unauthorized, deadDevice.StatusCode);
    }

    [Fact]
    public async Task Another_users_session_id_revokes_nothing_and_still_answers_204()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var victimId = await api.RegisterAsync("offret@example.com", Password);
        (await api.LoginAsync("offret@example.com", Password)).Dispose();

        var victimSession = (await OwnSessionIdAsync(api))!.Value;
        var victimCookie = api.RefreshCookie!;

        await api.RegisterAsync("angriparen@example.com", Password);
        (await api.LoginAsync("angriparen@example.com", Password)).Dispose();

        using var response = await api.DeleteAsync($"/api/auth/sessions/{victimSession}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(victimId));

        using var victimStillWorks = await ReplayAsync(api, victimCookie);

        Assert.Equal(HttpStatusCode.OK, victimStillWorks.StatusCode);
    }

    [Fact]
    public async Task An_unknown_session_id_is_also_204()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync("okand.session@example.com", Password);
        (await api.LoginAsync("okand.session@example.com", Password)).Dispose();

        using var response = await api.DeleteAsync($"/api/auth/sessions/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Revoking_your_own_current_session_clears_your_cookie()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync("sjalvmord@example.com", Password);
        (await api.LoginAsync("sjalvmord@example.com", Password)).Dispose();

        var own = (await OwnSessionIdAsync(api))!.Value;

        using var response = await api.DeleteAsync($"/api/auth/sessions/{own}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.Null(api.RefreshCookie);
    }

    [Fact]
    public async Task A_session_id_survives_the_rotation_that_changes_it()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync("gammalt.id@example.com", Password);
        (await api.LoginAsync("gammalt.id@example.com", Password)).Dispose();

        var idBeforeRotating = (await OwnSessionIdAsync(api))!.Value;

        for (var rotation = 0; rotation < 2; rotation++)
        {
            using var refreshed = await api.PostAsync("/api/auth/refresh");
            using var document = await AuthApiHarness.ReadJsonAsync(refreshed);

            api.AccessToken = document.RootElement.GetProperty("accessToken").GetString();
        }

        Assert.NotEqual(idBeforeRotating, (await OwnSessionIdAsync(api))!.Value);

        using var response = await api.DeleteAsync($"/api/auth/sessions/{idBeforeRotating}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, api.RefreshTokens.LiveSessionCount(userId));
    }

    [Fact]
    public async Task Logging_out_immediately_invalidates_the_access_token()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync("utloggad@example.com", Password);
        (await api.LoginAsync("utloggad@example.com", Password)).Dispose();

        var dead = api.RefreshCookie!;

        using var response = await api.PostAsync("/api/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(api.RefreshCookie);
        Assert.Equal(0, api.RefreshTokens.LiveSessionCount(userId));

        using var sessions = await api.GetAsync("/api/auth/sessions");

        Assert.Equal(HttpStatusCode.Unauthorized, sessions.StatusCode);

        using var replayed = await ReplayAsync(api, dead);

        Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);
    }

    [Fact]
    public async Task Logging_out_works_with_no_cookie_no_token_and_a_forged_cookie()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using (var nothing = await api.PostAsync("/api/auth/logout"))
        {
            Assert.Equal(HttpStatusCode.NoContent, nothing.StatusCode);
        }

        using var forged = await ReplayLogoutAsync(api, "a-token-this-server-never-issued");

        Assert.Equal(HttpStatusCode.NoContent, forged.StatusCode);
    }

    private static async Task<Guid?> OwnSessionIdAsync(AuthApiHarness api)
    {
        using var response = await api.GetAsync("/api/auth/sessions");
        using var document = await AuthApiHarness.ReadJsonAsync(response);

        foreach (var session in document.RootElement.EnumerateArray())
        {
            if (session.GetProperty("isCurrent").GetBoolean())
            {
                return session.GetProperty("id").GetGuid();
            }
        }

        return null;
    }

    private static async Task<Guid> OtherSessionIdAsync(AuthApiHarness api)
    {
        using var response = await api.GetAsync("/api/auth/sessions");
        using var document = await AuthApiHarness.ReadJsonAsync(response);

        foreach (var session in document.RootElement.EnumerateArray())
        {
            if (!session.GetProperty("isCurrent").GetBoolean())
            {
                return session.GetProperty("id").GetGuid();
            }
        }

        throw new InvalidOperationException("The caller has no session other than its own.");
    }

    private static Task<HttpResponseMessage> ReplayAsync(AuthApiHarness api, string cookieValue) =>
        SendWithCookieAsync(api, "/api/auth/refresh", cookieValue);

    private static Task<HttpResponseMessage> ReplayLogoutAsync(AuthApiHarness api, string cookieValue) =>
        SendWithCookieAsync(api, "/api/auth/logout", cookieValue);

    private static async Task<HttpResponseMessage> SendWithCookieAsync(
        AuthApiHarness api,
        string path,
        string cookieValue)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative));

        request.Headers.Add("Cookie", $"{AuthApiHarness.RefreshCookieName}={cookieValue}");

        return await api.ClientWithoutCookies.SendAsync(request);
    }
}
