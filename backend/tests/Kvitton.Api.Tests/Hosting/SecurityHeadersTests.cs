using System.Net;
using Kvitton.Api.Hosting;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Hosting;

public class SecurityHeadersTests
{
    private const string IndexHtml = "<!doctype html><title>Kvitton</title><app-root></app-root>";

    [Fact]
    public async Task A_refused_request_still_carries_every_security_header()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/receipts");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertAppSecurityHeaders(response);
        Assert.True(response.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task An_unmatched_route_carries_the_headers()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/nope");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertAppSecurityHeaders(response);
    }

    [Fact]
    public async Task The_content_security_policy_is_the_app_policy()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/nope");

        Assert.Equal(
            SecurityHeadersMiddleware.ContentSecurityPolicy,
            Assert.Single(response.Headers.GetValues("Content-Security-Policy")));

        var policy = SecurityHeadersMiddleware.ContentSecurityPolicy;
        Assert.Contains("script-src 'self';", policy);
        Assert.DoesNotContain("script-src 'self' 'unsafe-inline'", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.Contains("img-src 'self' data: blob: https://tile.openstreetmap.org;", policy);
        Assert.Contains("connect-src 'self' https://tile.openstreetmap.org;", policy);
        Assert.DoesNotContain("*.tile.openstreetmap.org", policy);
    }

    [Fact]
    public async Task Hsts_is_not_sent_over_plain_http()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, "http://localhost/api/nope");
        using var response = await api.ClientWithoutCookies.SendAsync(request);

        Assert.False(response.Headers.Contains("Strict-Transport-Security"));

        AssertAppSecurityHeaders(response);
    }

    [Fact]
    public async Task The_angular_shell_and_its_assets_carry_the_headers()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        foreach (var path in new[] { "/", "/receipts/1", "/main.js" })
        {
            using var response = await api.GetAsync(path);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            AssertAppSecurityHeaders(response);
        }
    }

    [Fact]
    public async Task The_receipt_image_keeps_its_own_stricter_policy()
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add("fotograf@example.com", "Str0ngPassword", emailVerified: true, KvittonRoles.User);
        (await api.LoginAsync("fotograf@example.com", "Str0ngPassword")).Dispose();

        var bytes = "kvitto"u8.ToArray();
        api.ReceiptImages.Image = new StoredBytes(bytes, "image/jpeg", FileHash.Compute(bytes));

        using var response = await api.GetAsync("/api/receipts/6a3f1c14-9b2e-4a77-8f01-2c9d5e6b7a30/image");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(
            "default-src 'none'; sandbox",
            Assert.Single(response.Headers.GetValues("Content-Security-Policy")));

        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    private static void AssertAppSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));

        var permissionsPolicy = Assert.Single(response.Headers.GetValues("Permissions-Policy"));
        Assert.Contains("camera=(self)", permissionsPolicy);
        Assert.Contains("geolocation=(self)", permissionsPolicy);
        Assert.Contains("microphone=()", permissionsPolicy);

        Assert.True(response.Headers.Contains("Content-Security-Policy"));
    }

    private sealed class TemporaryWebRoot : IDisposable
    {
        public TemporaryWebRoot()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "kvitton-security-header-tests",
                Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(Path);

            File.WriteAllText(System.IO.Path.Combine(Path, "index.html"), IndexHtml);
            File.WriteAllText(System.IO.Path.Combine(Path, "main.js"), "console.log('kvitton');");
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
