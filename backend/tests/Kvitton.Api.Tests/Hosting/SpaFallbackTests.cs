using System.Net;
using Kvitton.Api.Tests.AuthFlow;

namespace Kvitton.Api.Tests.Hosting;

public class SpaFallbackTests
{
    private const string IndexHtml = "<!doctype html><title>Kvitton</title><app-root></app-root>";
    private const string ScriptFile = "console.log('kvitton');";

    private const string HashedScriptName = "main-A1b2C3d4.js";

    [Fact]
    public async Task A_deep_link_serves_the_application()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync("/receipts/8f6f6d3a-0000-4000-8000-000000000002");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(IndexHtml, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_root_serves_the_application()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(IndexHtml, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_real_asset_is_served_as_itself()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync("/main.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ScriptFile, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_content_hashed_bundle_is_cached_for_a_year_and_immutable()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync($"/{HashedScriptName}");

        var cacheControl = response.Headers.CacheControl;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(cacheControl?.Public);
        Assert.Equal(TimeSpan.FromDays(365), cacheControl?.MaxAge);
        Assert.Contains("immutable", cacheControl?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_un_hashed_asset_is_stored_but_revalidated_every_time()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync("/main.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoCache);
        Assert.Null(response.Headers.CacheControl?.MaxAge);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/receipts/8f6f6d3a-0000-4000-8000-000000000002")]
    public async Task The_application_shell_is_never_served_stale(string path)
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoCache);
    }

    [Fact]
    public async Task A_missing_asset_is_still_a_404()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync("/main-8f6f6d3a.js");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_api_route_is_not_the_application()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync("/api/nope");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal("request.not_found", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task A_wrong_verb_on_an_api_route_is_not_the_application_either()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync("/api/auth/login");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_body_the_api_cannot_read_is_not_answered_by_the_application()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/auth/login", UriKind.Relative));

        using var response = await api.ClientWithoutCookies.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_protected_api_route_still_challenges()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync("/api/receipts");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_application_is_reachable_without_signing_in()
    {
        using var wwwroot = new TemporaryWebRoot();
        await using var api = await AuthApiHarness.StartWithWebRootAsync(wwwroot.Path);

        using var response = await api.GetAsync("/login");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");
    }

    private sealed class TemporaryWebRoot : IDisposable
    {
        public TemporaryWebRoot()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "kvitton-spa-tests",
                Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(Path);

            File.WriteAllText(System.IO.Path.Combine(Path, "index.html"), IndexHtml);
            File.WriteAllText(System.IO.Path.Combine(Path, "main.js"), ScriptFile);
            File.WriteAllText(System.IO.Path.Combine(Path, HashedScriptName), ScriptFile);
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
