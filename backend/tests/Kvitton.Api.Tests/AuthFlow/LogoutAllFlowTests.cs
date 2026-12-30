using System.Net;

namespace Kvitton.Api.Tests.AuthFlow;

public class LogoutAllFlowTests
{
    private const string Address = "logga.ut.alla@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task It_ends_every_session_including_the_caller_s_own_and_clears_the_cookie()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Address, Password);

        (await api.LoginAsync(Address, Password)).Dispose();
        var otherDevice = api.RefreshCookie!;

        (await api.LoginAsync(Address, Password)).Dispose();

        Assert.Equal(2, api.RefreshTokens.LiveSessionCount(userId));

        using var response = await api.PostAsync("/api/auth/logout-all");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(api.RefreshCookie);
        Assert.Equal(0, api.RefreshTokens.LiveSessionCount(userId));

        using var deadOther = await ReplayRefreshAsync(api, otherDevice);

        Assert.Equal(HttpStatusCode.Unauthorized, deadOther.StatusCode);
    }

    [Fact]
    public async Task The_old_access_token_is_rejected_after_logout_all()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Address, Password);
        (await api.LoginAsync(Address, Password)).Dispose();

        (await api.PostAsync("/api/auth/logout-all")).Dispose();

        using var response = await api.PostAsync("/api/auth/logout-all");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_refresh_cookie_alone_cannot_sign_the_owner_out_of_everything()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Address, Password);
        (await api.LoginAsync(Address, Password)).Dispose();

        api.AccessToken = null;

        using var response = await api.PostAsync("/api/auth/logout-all");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(userId));
    }

    private static async Task<HttpResponseMessage> ReplayRefreshAsync(AuthApiHarness api, string cookieValue)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri("/api/auth/refresh", UriKind.Relative));

        request.Headers.Add("Cookie", $"{AuthApiHarness.RefreshCookieName}={cookieValue}");

        return await api.ClientWithoutCookies.SendAsync(request);
    }
}
