using System.Net;

namespace Kvitton.Api.Tests.AuthFlow;

public class LoginFlowTests
{
    private const string Email = "inloggad@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task A_correct_password_returns_a_session_and_a_refresh_cookie()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Email, Password);

        using var response = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = Password, rememberMe = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var root = document.RootElement;

        Assert.Equal(userId, root.GetProperty("userId").GetGuid());
        Assert.Equal(Email, root.GetProperty("email").GetString());
        Assert.Equal(["User"], root.GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
        Assert.NotEmpty(root.GetProperty("accessToken").GetString()!);

        Assert.True(root.GetProperty("expiresAtUtc").GetDateTimeOffset() > DateTimeOffset.UtcNow);

        Assert.False(root.TryGetProperty("refreshToken", out _));
        Assert.NotNull(api.RefreshCookie);
    }

    [Fact]
    public async Task The_refresh_cookie_carries_every_attribute_spec_8_1_requires()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        using var response = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = Password });

        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(AuthApiHarness.RefreshCookieName + "=", StringComparison.Ordinal));

        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_refresh_cookie_is_scoped_to_the_auth_routes_and_withheld_over_http()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        Assert.NotEmpty(api.Cookies.GetCookieHeader(new Uri("https://localhost/api/auth/refresh")));

        Assert.Empty(api.Cookies.GetCookieHeader(new Uri("https://localhost/api/receipts")));

        Assert.Empty(api.Cookies.GetCookieHeader(new Uri("http://localhost/api/auth/refresh")));
    }

    [Fact]
    public async Task Remember_me_makes_the_cookie_outlive_the_browser()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        using var response = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = Password, rememberMe = true });

        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(AuthApiHarness.RefreshCookieName + "=", StringComparison.Ordinal));

        Assert.Contains("expires=", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Without_remember_me_it_is_a_session_cookie()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        using var response = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = Password, rememberMe = false });

        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(AuthApiHarness.RefreshCookieName + "=", StringComparison.Ordinal));

        Assert.DoesNotContain("expires=", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("max-age=", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Remember_me_defaults_to_the_shorter_session_when_the_client_omits_it()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        using var response = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = Password });

        Assert.DoesNotContain(
            "expires=",
            Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(AuthApiHarness.RefreshCookieName + "=", StringComparison.Ordinal)),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_unknown_address_and_a_wrong_password_are_one_answer()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        using var wrongPassword = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = "Wr0ngPassword" });

        using var unknownAddress = await api.PostAsync(
            "/api/auth/login",
            new { email = "ingen.har.denna@example.com", password = Password });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownAddress.StatusCode);

        Assert.Equal("auth.invalid_credentials", await AuthApiHarness.ErrorCodeAsync(wrongPassword));
        Assert.Equal("auth.invalid_credentials", await AuthApiHarness.ErrorCodeAsync(unknownAddress));

        Assert.Equal(
            await wrongPassword.Content.ReadAsStringAsync(),
            (await unknownAddress.Content.ReadAsStringAsync()).Replace(
                await TraceIdOf(unknownAddress),
                await TraceIdOf(wrongPassword),
                StringComparison.Ordinal));

        Assert.Null(api.RefreshCookie);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_and_the_right_one_is_refused_too()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        for (var attempt = 1; attempt < FakeAccountDirectory.MaxFailedAttempts; attempt++)
        {
            using var refused = await api.PostAsync(
                "/api/auth/login",
                new { email = Email, password = "Wr0ngPassword" });

            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        using var fifth = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = "Wr0ngPassword" });

        Assert.Equal(HttpStatusCode.Forbidden, fifth.StatusCode);
        Assert.Equal("auth.account_locked", await AuthApiHarness.ErrorCodeAsync(fifth));

        using var correct = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = Password });

        Assert.Equal(HttpStatusCode.Forbidden, correct.StatusCode);
        Assert.Equal("auth.account_locked", await AuthApiHarness.ErrorCodeAsync(correct));
    }

    [Theory]
    [InlineData("", Password)]
    [InlineData(Email, "")]
    public async Task A_blank_submission_is_refused_without_counting_towards_lockout(
        string email,
        string password)
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var response = await api.PostAsync("/api/auth/login", new { email, password });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        Assert.Equal(0, api.Accounts.Find(Email)!.FailedAttempts);

        using var login = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task An_unverified_account_can_sign_in_and_browse()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        Assert.False(api.Accounts.Find(Email)!.EmailVerified);

        using var login = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(login);

        api.AccessToken = document.RootElement.GetProperty("accessToken").GetString();

        using var sessions = await api.GetAsync("/api/auth/sessions");

        Assert.Equal(HttpStatusCode.OK, sessions.StatusCode);
    }

    [Fact]
    public async Task The_issued_token_is_accepted_by_the_real_bearer_handler()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        using var response = await api.GetAsync("/api/auth/sessions");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_session_list_is_the_callers_own_and_comes_from_the_token()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var mine = await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        using var response = await api.GetAsync("/api/auth/sessions");

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var session = Assert.Single(document.RootElement.EnumerateArray());

        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(mine));
        Assert.True(session.GetProperty("isCurrent").GetBoolean());
        Assert.Equal(AuthApiHarness.CallerAddress, session.GetProperty("ipAddress").GetString());
        Assert.Contains("Kvitton.Api.Tests", session.GetProperty("deviceLabel").GetString()!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_guarded_route_without_a_token_is_a_bodiless_401()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/auth/sessions");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        Assert.Empty(await response.Content.ReadAsStringAsync());
        Assert.NotEmpty(response.Headers.WwwAuthenticate);
    }

    [Fact]
    public async Task A_token_this_server_did_not_sign_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);
        (await api.LoginAsync(Email, Password)).Dispose();

        api.AccessToken = api.AccessToken![..^1] + (api.AccessToken[^1] == 'a' ? 'b' : 'a');

        using var response = await api.GetAsync("/api/auth/sessions");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("https://somewhere.else", AuthApiHarness.TestAudience)]
    [InlineData(AuthApiHarness.TestIssuer, "some-other-audience")]
    public async Task A_token_signed_with_the_right_key_for_the_wrong_server_is_refused(
        string issuer,
        string audience)
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Email, Password);

        api.AccessToken = AuthApiHarness.ForgeAccessToken(userId, Email, issuer, audience);

        using var response = await api.GetAsync("/api/auth/sessions");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_expired_token_is_refused_once_the_clock_skew_is_past()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Email, Password);

        api.AccessToken = AuthApiHarness.ForgeAccessToken(
            userId,
            Email,
            AuthApiHarness.TestIssuer,
            AuthApiHarness.TestAudience,
            expiresAt: DateTimeOffset.UtcNow.AddMinutes(-2));

        using var response = await api.GetAsync("/api/auth/sessions");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    private static async Task<string> TraceIdOf(HttpResponseMessage response)
    {
        using var document = await AuthApiHarness.ReadJsonAsync(response);

        return document.RootElement.GetProperty("traceId").GetString()!;
    }
}
