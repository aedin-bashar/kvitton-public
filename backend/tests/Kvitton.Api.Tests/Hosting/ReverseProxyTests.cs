using System.Net;
using System.Net.Http.Json;
using Kvitton.Api.Tests.AuthFlow;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Api.Tests.Hosting;

public class ReverseProxyTests
{
    private const string Email = "kvitto@example.com";
    private const string Password = "Str0ngPassword";

    private const string RealClient = "198.51.100.9";

    private static (string Key, string Value) ProxyIsTrusted =>
        ("ReverseProxy:KnownProxies:0", AuthApiHarness.CallerAddress);

    [Fact]
    public async Task Without_a_configured_proxy_a_forwarded_address_is_ignored()
    {
        await using var api = await AuthApiHarness.StartAsync();

        Assert.Equal(AuthApiHarness.CallerAddress, await AddressRecordedBySessionAsync(api));
    }

    [Fact]
    public async Task A_configured_proxy_may_name_the_caller()
    {
        await using var api = await AuthApiHarness.StartAsync(ProxyIsTrusted);

        Assert.Equal(RealClient, await AddressRecordedBySessionAsync(api));
    }

    [Fact]
    public async Task A_forwarded_address_from_an_unnamed_machine_is_ignored()
    {
        await using var api = await AuthApiHarness.StartAsync(("ReverseProxy:KnownProxies:0", "192.0.2.7"));

        Assert.Equal(AuthApiHarness.CallerAddress, await AddressRecordedBySessionAsync(api));
    }

    [Fact]
    public async Task Only_the_last_hop_is_believed()
    {
        await using var api = await AuthApiHarness.StartAsync(ProxyIsTrusted);

        var recorded = await AddressRecordedBySessionAsync(api, $"203.0.113.99, {RealClient}");

        Assert.Equal(RealClient, recorded);
    }

    [Fact]
    public async Task Two_clients_behind_one_proxy_get_two_rate_limiting_buckets()
    {
        await using var api = await AuthApiHarness.StartAsync(
            ProxyIsTrusted,
            ("RateLimiting:Enabled", "true"),
            ("RateLimiting:AuthPermitPerMinute", "1"));

        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync(api, RealClient));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync(api, "198.51.100.10"));

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginStatusAsync(api, RealClient));

        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync(api, "198.51.100.11"));
    }

    [Fact]
    public async Task A_trusted_proxy_may_correct_the_scheme()
    {
        await using var api = await AuthApiHarness.StartAsync(EchoScheme, ProxyIsTrusted);

        using var response = await api.ClientWithoutCookies.SendAsync(
            Request(HttpMethod.Get, "/probe/scheme", ("X-Forwarded-Proto", "http")));

        Assert.Equal("http", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_unnamed_machine_may_not_correct_the_scheme()
    {
        await using var api = await AuthApiHarness.StartAsync(EchoScheme);

        using var response = await api.ClientWithoutCookies.SendAsync(
            Request(HttpMethod.Get, "/probe/scheme", ("X-Forwarded-Proto", "http")));

        Assert.Equal("https", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_framework_defaults_are_cleared_rather_than_added_to()
    {
        await using var api = await AuthApiHarness.StartAsync(ProxyIsTrusted);

        var options = api.Services
            .GetRequiredService<IOptions<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>>()
            .Value;

        Assert.Equal(IPAddress.Parse(AuthApiHarness.CallerAddress), Assert.Single(options.KnownProxies));
        Assert.Empty(options.KnownIPNetworks);
        Assert.Equal(1, options.ForwardLimit);
    }

    [Fact]
    public async Task With_no_proxy_configured_the_middleware_is_given_nothing_to_do()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var options = api.Services
            .GetRequiredService<IOptions<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>>()
            .Value;

        Assert.Equal(Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.None, options.ForwardedHeaders);
        Assert.Empty(options.KnownProxies);
        Assert.Empty(options.KnownIPNetworks);
    }

    [Fact]
    public async Task A_known_proxy_that_is_not_an_address_stops_the_host()
    {
        var failure = await Assert.ThrowsAsync<OptionsValidationException>(
            () => AuthApiHarness.StartAsync(("ReverseProxy:KnownProxies:0", "nginx")));

        Assert.Contains("ReverseProxy:KnownProxies", failure.Message, StringComparison.Ordinal);
    }

    private static void EchoScheme(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/probe/scheme", (HttpContext context) => context.Request.Scheme);

    private static async Task<string?> AddressRecordedBySessionAsync(
        AuthApiHarness api,
        string forwardedFor = RealClient)
    {
        api.Accounts.Add(Email, Password, emailVerified: true);

        using var login = await api.Client.SendAsync(
            Request(HttpMethod.Post, "/api/auth/login", ("X-Forwarded-For", forwardedFor))
                .WithJson(new { email = Email, password = Password }));

        using var document = await AuthApiHarness.ReadJsonAsync(login);

        api.AccessToken = document.RootElement.GetProperty("accessToken").GetString();

        using var sessions = await api.GetAsync("/api/auth/sessions");
        using var listed = await AuthApiHarness.ReadJsonAsync(sessions);

        return listed.RootElement
            .EnumerateArray()
            .Single()
            .GetProperty("ipAddress")
            .GetString();
    }

    private static async Task<HttpStatusCode> LoginStatusAsync(AuthApiHarness api, string forwardedFor)
    {
        using var response = await api.ClientWithoutCookies.SendAsync(
            Request(HttpMethod.Post, "/api/auth/login", ("X-Forwarded-For", forwardedFor))
                .WithJson(new { email = "nobody@example.com", password = "Wr0ngPassword" }));

        return response.StatusCode;
    }

    private static HttpRequestMessage Request(
        HttpMethod method,
        string path,
        params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));

        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        return request;
    }
}

internal static class RequestBodyExtensions
{
    public static HttpRequestMessage WithJson(this HttpRequestMessage request, object body)
    {
        request.Content = JsonContent.Create(body);

        return request;
    }
}
