using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kvitton.Api.Endpoints;
using Kvitton.Api.RateLimiting;
using Kvitton.Api.Tests.Endpoints;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Kvitton.Api.Tests.RateLimiting;

public class AuthRateLimitingTests
{
    private const string SomeAddress = "203.0.113.7";
    private const string AnotherAddress = "198.51.100.4";

    private const string ClientAddressHeader = "X-Test-Client";

    [Fact]
    public async Task Requests_inside_the_limit_are_not_throttled()
    {
        await using var harness = await Harness.StartAsync(("RateLimiting:AuthPermitPerMinute", "5"));

        var status = await harness.HammerAsync("/api/auth/login", SomeAddress, times: 5);

        Assert.NotEqual(HttpStatusCode.TooManyRequests, status);
    }

    [Fact]
    public async Task The_request_after_the_limit_is_refused()
    {
        await using var harness = await Harness.StartAsync(("RateLimiting:AuthPermitPerMinute", "5"));

        var status = await harness.HammerAsync("/api/auth/login", SomeAddress, times: 6);

        Assert.Equal(HttpStatusCode.TooManyRequests, status);
    }

    [Fact]
    public async Task A_refusal_is_a_problem_document_with_a_stable_error_code()
    {
        await using var harness = await Harness.StartAsync(("RateLimiting:AuthPermitPerMinute", "1"));

        (await harness.PostAsync("/api/auth/login", SomeAddress)).Dispose();

        using var refused = await harness.PostAsync("/api/auth/login", SomeAddress);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await refused.Content.ReadAsStringAsync());

        Assert.Equal("rate_limit.exceeded", document.RootElement.GetProperty("errorCode").GetString());

        Assert.True(refused.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.True(document.RootElement.GetProperty("retryAfterSeconds").GetInt32() > 0);
    }

    [Fact]
    public async Task The_limit_is_counted_per_client_address()
    {
        await using var harness = await Harness.StartAsync(("RateLimiting:AuthPermitPerMinute", "2"));

        await harness.HammerAsync("/api/auth/login", SomeAddress, times: 3);

        using var other = await harness.PostAsync("/api/auth/login", AnotherAddress);

        Assert.NotEqual(HttpStatusCode.TooManyRequests, other.StatusCode);
    }

    [Fact]
    public async Task An_ipv4_client_seen_over_ipv6_shares_one_bucket()
    {
        await using var harness = await Harness.StartAsync(("RateLimiting:AuthPermitPerMinute", "2"));

        await harness.HammerAsync("/api/auth/login", SomeAddress, times: 2);

        using var mapped = await harness.PostAsync("/api/auth/login", $"::ffff:{SomeAddress}");

        Assert.Equal(HttpStatusCode.TooManyRequests, mapped.StatusCode);
    }

    [Theory]
    [InlineData("/api/auth/register")]
    [InlineData("/api/auth/resend-verification")]
    [InlineData("/api/auth/forgot-password")]
    public async Task The_endpoints_that_send_mail_take_the_hourly_limit(string path)
    {
        await using var harness = await Harness.StartAsync(
            ("RateLimiting:AuthPermitPerMinute", "10000"),
            ("RateLimiting:EmailPermitPerHour", "2"));

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            await harness.HammerAsync(path, SomeAddress, times: 3));
    }

    [Fact]
    public async Task The_two_policies_have_separate_budgets()
    {
        await using var harness = await Harness.StartAsync(
            ("RateLimiting:AuthPermitPerMinute", "3"),
            ("RateLimiting:EmailPermitPerHour", "2"));

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            await harness.HammerAsync("/api/auth/forgot-password", SomeAddress, times: 3));

        using var login = await harness.PostAsync("/api/auth/login", SomeAddress);

        Assert.NotEqual(HttpStatusCode.TooManyRequests, login.StatusCode);
    }

    [Fact]
    public async Task Every_auth_endpoint_carries_a_rate_limiting_policy()
    {
        await using var harness = await Harness.StartAsync();

        Assert.NotEmpty(harness.Endpoints);

        foreach (var endpoint in harness.Endpoints)
        {
            var policy = endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>();

            Assert.NotNull(policy);
            Assert.True(
                policy.PolicyName is KvittonRateLimitPolicies.Auth or KvittonRateLimitPolicies.AuthEmail,
                $"{endpoint.DisplayName} resolved to the policy '{policy.PolicyName}', which is not one of Kvitton's.");
        }
    }

    [Fact]
    public async Task Switching_the_limiter_off_lets_everything_through()
    {
        await using var harness = await Harness.StartAsync(
            ("RateLimiting:Enabled", "false"),
            ("RateLimiting:AuthPermitPerMinute", "1"),
            ("RateLimiting:EmailPermitPerHour", "1"));

        Assert.NotEqual(
            HttpStatusCode.TooManyRequests,
            await harness.HammerAsync("/api/auth/login", SomeAddress, times: 20));

        Assert.NotEqual(
            HttpStatusCode.TooManyRequests,
            await harness.HammerAsync("/api/auth/forgot-password", SomeAddress, times: 20));
    }

    private sealed class Harness : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly HttpClient _client;

        private Harness(WebApplication app, HttpClient client)
        {
            _app = app;
            _client = client;
        }

        public static async Task<Harness> StartAsync(params (string Key, string Value)[] settings)
        {
            var builder = WebApplication.CreateSlimBuilder();

            builder.WebHost.UseTestServer();

            builder.Configuration.AddInMemoryCollection(
                settings.ToDictionary(setting => setting.Key, setting => (string?)setting.Value));

            builder.Services.AddKvittonRateLimiting(builder.Configuration);
            builder.Services.AddRouting();
            builder.Services.AddAuthorization();

            builder.Services.AddScoped<IIdentityService, StubIdentityService>();
            builder.Services.AddScoped<IAdminSettingsStore, StubAdminSettingsStore>();
            builder.Services.AddScoped<IEmailVerificationSender, StubEmailVerificationSender>();
            builder.Services.AddScoped<IPasswordResetSender, StubPasswordResetSender>();
            builder.Services.AddScoped<IAccessTokenIssuer, StubAccessTokenIssuer>();
            builder.Services.AddScoped<IRefreshTokenService, StubRefreshTokenService>();
            builder.Services.AddScoped<ICurrentUser, StubCurrentUser>();

            var app = builder.Build();

            app.Use(async (context, next) =>
            {
                var declared = context.Request.Headers[ClientAddressHeader].ToString();

                context.Connection.RemoteIpAddress =
                    string.IsNullOrEmpty(declared) ? null : IPAddress.Parse(declared);

                await next(context);
            });

            app.UseRateLimiter();
            app.UseAuthorization();
            app.MapAuthEndpoints();

            await app.StartAsync();

            return new Harness(app, app.GetTestClient());
        }

        public IReadOnlyList<Endpoint> Endpoints =>
            [.. ((IEndpointRouteBuilder)_app).DataSources.SelectMany(source => source.Endpoints)];

        public async Task<HttpResponseMessage> PostAsync(string path, string clientAddress)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = JsonContent.Create(new
                {
                    email = "someone@example.com",
                    password = "Str0ngPassword",
                }),
            };

            request.Headers.Add(ClientAddressHeader, clientAddress);

            return await _client.SendAsync(request);
        }

        public async Task<HttpStatusCode> HammerAsync(string path, string clientAddress, int times)
        {
            HttpStatusCode? status = null;

            for (var attempt = 0; attempt < times; attempt++)
            {
                using var response = await PostAsync(path, clientAddress);

                status = response.StatusCode;
            }

            return status ?? throw new ArgumentOutOfRangeException(nameof(times));
        }

        public async ValueTask DisposeAsync()
        {
            _client.Dispose();

            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
