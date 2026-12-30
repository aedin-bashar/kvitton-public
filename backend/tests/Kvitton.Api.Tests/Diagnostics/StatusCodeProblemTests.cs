using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Kvitton.Api.Diagnostics;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.Diagnostics;

public class StatusCodeProblemTests
{
    private const string Email = "kvitto@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task An_unknown_api_route_answers_a_problem_document()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/nope");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal("request.not_found", document.RootElement.GetProperty("errorCode").GetString());

        Assert.Equal(
            CorrelationIdOf(response),
            document.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task A_body_of_the_wrong_type_answers_a_problem_document()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/auth/login", UriKind.Relative))
        {
            Content = new StringContent("email=someone", Encoding.UTF8, new MediaTypeHeaderValue("text/plain")),
        };

        using var response = await api.ClientWithoutCookies.SendAsync(request);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(
            "request.unsupported_media_type",
            document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task A_request_with_no_body_at_all_answers_a_problem_document()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/auth/login", UriKind.Relative));

        using var response = await api.ClientWithoutCookies.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal("request.malformed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task A_malformed_body_answers_a_problem_document()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/auth/login", UriKind.Relative))
        {
            Content = new StringContent("{ this is not json", Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };

        using var response = await api.ClientWithoutCookies.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal("request.malformed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task A_wrong_verb_answers_a_problem_document()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/auth/login");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal("request.not_found", document.RootElement.GetProperty("errorCode").GetString());

        Assert.Equal("request.method_not_allowed", StatusCodeProblems.CodeFor(405));
    }

    [Fact]
    public async Task A_missing_route_says_nothing_about_what_would_have_matched()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/receipts/all-of-them");

        var body = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("all-of-them", body, StringComparison.Ordinal);
        Assert.DoesNotContain("/api/receipts", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_authentication_challenge_keeps_its_empty_body()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/receipts");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");

        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_authorisation_refusal_keeps_its_empty_body()
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(Email, Password, emailVerified: false, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        using var response = await api.PostAsync("/api/receipts");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_endpoints_own_failure_is_left_exactly_as_it_was()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync(
            "/api/auth/login",
            new { email = "nobody@example.com", password = "Wr0ngPassword" });

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(
            "auth.invalid_credentials",
            document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task A_failure_outside_the_api_is_left_to_the_application()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/receipts/42");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void Every_status_has_a_code_and_the_unnamed_ones_share_one()
    {
        Assert.Equal("request.malformed", StatusCodeProblems.CodeFor(400));
        Assert.Equal("request.not_found", StatusCodeProblems.CodeFor(404));
        Assert.Equal("request.method_not_allowed", StatusCodeProblems.CodeFor(405));
        Assert.Equal("request.unsupported_media_type", StatusCodeProblems.CodeFor(415));
        Assert.Equal("request.rejected", StatusCodeProblems.CodeFor(413));
        Assert.Equal("request.rejected", StatusCodeProblems.CodeFor(406));
    }

    private static string? CorrelationIdOf(HttpResponseMessage response) =>
        response.Headers.TryGetValues(CorrelationIdMiddleware.HeaderName, out var values)
            ? values.Single()
            : null;
}
