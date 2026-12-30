using System.Net;

namespace Kvitton.Api.Tests.AuthFlow;

public class PasswordChangeFlowTests
{
    private const string Address = "byta.losen@example.com";
    private const string Current = "Str0ngPassword";
    private const string Next = "N1ttonHundraTjugo";

    [Fact]
    public async Task A_successful_change_keeps_this_session_and_ends_the_others()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Address, Current);

        (await api.LoginAsync(Address, Current)).Dispose();
        var otherDevice = api.RefreshCookie!;

        (await api.LoginAsync(Address, Current)).Dispose();

        Assert.Equal(2, api.RefreshTokens.LiveSessionCount(userId));

        using (var changed = await api.PostAsync(
            "/api/auth/change-password",
            new { currentPassword = Current, newPassword = Next }))
        {
            Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        }

        Assert.NotNull(api.RefreshCookie);

        using (var stillMine = await api.PostAsync("/api/auth/refresh"))
        {
            Assert.Equal(HttpStatusCode.OK, stillMine.StatusCode);
        }

        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(userId));

        using var deadDevice = await ReplayRefreshAsync(api, otherDevice);

        Assert.Equal(HttpStatusCode.Unauthorized, deadDevice.StatusCode);

        using var again = await api.PostAsync(
            "/api/auth/login",
            new { email = Address, password = Next });

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task A_wrong_current_password_is_a_validation_error_on_that_field()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Address, Current);
        (await api.LoginAsync(Address, Current)).Dispose();

        using var response = await api.PostAsync(
            "/api/auth/change-password",
            new { currentPassword = "Wr0ngPassword", newPassword = Next });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.True(document.RootElement.GetProperty("errors").TryGetProperty("currentPassword", out _));

        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(userId));
    }

    [Fact]
    public async Task A_new_password_that_fails_the_policy_is_a_validation_error_on_the_new_field()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Address, Current);
        (await api.LoginAsync(Address, Current)).Dispose();

        using var response = await api.PostAsync(
            "/api/auth/change-password",
            new { currentPassword = Current, newPassword = "short" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.True(document.RootElement.GetProperty("errors").TryGetProperty("newPassword", out _));
    }

    [Fact]
    public async Task An_empty_body_is_a_validation_error_naming_both_fields()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Address, Current);
        (await api.LoginAsync(Address, Current)).Dispose();

        using var response = await api.PostAsync(
            "/api/auth/change-password",
            new { currentPassword = "", newPassword = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var errors = document.RootElement.GetProperty("errors");

        Assert.True(errors.TryGetProperty("currentPassword", out _));
        Assert.True(errors.TryGetProperty("newPassword", out _));
    }

    [Fact]
    public async Task A_caller_with_no_token_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Address, Current);
        (await api.LoginAsync(Address, Current)).Dispose();

        api.AccessToken = null;

        using var response = await api.PostAsync(
            "/api/auth/change-password",
            new { currentPassword = Current, newPassword = Next });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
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
