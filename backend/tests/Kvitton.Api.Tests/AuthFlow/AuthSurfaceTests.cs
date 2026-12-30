using System.Net;
using System.Net.Http.Json;
using Kvitton.Api.Diagnostics;

namespace Kvitton.Api.Tests.AuthFlow;

public class AuthSurfaceTests
{
    private const string Email = "ytan@example.com";
    private const string Password = "Str0ngPassword";

    public static TheoryData<string, string> MappedRoutes => new()
    {
        { "POST", "/api/auth/register" },
        { "POST", "/api/auth/login" },
        { "POST", "/api/auth/refresh" },
        { "POST", "/api/auth/logout" },
        { "POST", "/api/auth/verify-email" },
        { "POST", "/api/auth/resend-verification" },
        { "POST", "/api/auth/forgot-password" },
        { "POST", "/api/auth/reset-password" },
        { "POST", "/api/auth/change-password" },
        { "POST", "/api/auth/logout-all" },
        { "GET", "/api/auth/sessions" },
        { "DELETE", "/api/auth/sessions/00000000-0000-0000-0000-000000000001" },
    };

    [Theory]
    [MemberData(nameof(MappedRoutes))]
    public async Task Every_route_spec_17_1_names_answers_at_that_path_and_method(
        string method,
        string path)
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var request = new HttpRequestMessage(
            new HttpMethod(method),
            new Uri(path, UriKind.Relative));

        using var response = await api.ClientWithoutCookies.SendAsync(request);

        Assert.NotEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task Every_endpoint_failure_is_a_problem_document_with_a_code_and_a_trace_id()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        var failures = new (string Path, object Body)[]
        {
            ("/api/auth/register", new { email = Email, password = Password }),
            ("/api/auth/login", new { email = Email, password = "Wr0ngPassword" }),
            ("/api/auth/refresh", new { }),
            ("/api/auth/verify-email", new { userId = Guid.NewGuid(), token = "junk" }),
            ("/api/auth/reset-password", new { userId = Guid.NewGuid(), token = "junk", newPassword = Password }),
        };

        foreach (var (path, body) in failures)
        {
            using var response = await api.ClientWithoutCookies.PostAsJsonAsync(path, body);

            Assert.False(response.IsSuccessStatusCode, path);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

            using var document = await AuthApiHarness.ReadJsonAsync(response);

            Assert.NotEmpty(document.RootElement.GetProperty("errorCode").GetString()!);

            var traceId = document.RootElement.GetProperty("traceId").GetString();

            Assert.Equal(
                Assert.Single(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName)),
                traceId);
        }
    }

    [Fact]
    public async Task An_unhandled_failure_tells_the_client_nothing_but_the_trace_id()
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.Identity.RegistrationThrows =
            new InvalidOperationException("A secret connection string and a stack frame.");

        using var response = await api.PostAsync(
            "/api/auth/register",
            new { email = Email, password = Password });

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("secret connection string", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal("internal.error", document.RootElement.GetProperty("errorCode").GetString());
        Assert.NotEmpty(document.RootElement.GetProperty("traceId").GetString()!);
    }

    [Fact]
    public async Task The_rate_limiter_is_off_in_this_suite_and_nothing_else_is()
    {
        await using var api = await AuthApiHarness.StartAsync();

        for (var attempt = 0; attempt < 40; attempt++)
        {
            using var response = await api.PostAsync(
                "/api/auth/login",
                new { email = Email, password = Password });

            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }
    }

    [Fact]
    public async Task The_whole_of_gate_1_runs_end_to_end()
    {
        await using var api = await AuthApiHarness.StartAsync();

        const string address = "gate.ett@example.com";
        const string first = "Str0ngPassword";
        const string second = "N1ttonHundraTjugo";

        var userId = await api.RegisterAsync(address, first);

        var link = api.VerificationEmails.LatestLinkFor(address)!.Value;

        using (var verified = await api.PostAsync(
            "/api/auth/verify-email",
            new { userId = link.UserId, token = link.Token }))
        {
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        }

        using (var login = await api.PostAsync(
            "/api/auth/login",
            new { email = address, password = first, rememberMe = true }))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);

            using var document = await AuthApiHarness.ReadJsonAsync(login);

            api.AccessToken = document.RootElement.GetProperty("accessToken").GetString();
        }

        Assert.Contains("expires=", RefreshCookieHeaderOf(api), StringComparison.OrdinalIgnoreCase);

        using (var refreshed = await api.PostAsync("/api/auth/refresh"))
        {
            Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);

            using var document = await AuthApiHarness.ReadJsonAsync(refreshed);

            api.AccessToken = document.RootElement.GetProperty("accessToken").GetString();
        }

        using (var guarded = await api.GetAsync("/api/auth/sessions"))
        {
            Assert.Equal(HttpStatusCode.OK, guarded.StatusCode);
        }

        (await api.PostAsync("/api/auth/forgot-password", new { email = address })).Dispose();

        var reset = api.ResetEmails.LatestLinkFor(address)!.Value;

        using (var applied = await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = reset.UserId, token = reset.Token, newPassword = second }))
        {
            Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        }

        Assert.Equal(0, api.RefreshTokens.LiveSessionCount(userId));

        using var again = await api.PostAsync(
            "/api/auth/login",
            new { email = address, password = second });

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    private static string RefreshCookieHeaderOf(AuthApiHarness api)
    {
        var cookie = api.Cookies
            .GetCookies(new Uri("https://localhost/api/auth"))[AuthApiHarness.RefreshCookieName];

        Assert.NotNull(cookie);

        return cookie.Expires == default ? "session" : "expires=" + cookie.Expires;
    }
}
