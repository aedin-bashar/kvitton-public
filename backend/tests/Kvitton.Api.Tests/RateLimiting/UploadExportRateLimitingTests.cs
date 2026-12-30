using System.Net;
using System.Net.Http.Headers;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.RateLimiting;

public class UploadExportRateLimitingTests
{
    private const string Email = "laddaupp@example.com";
    private const string Password = "Str0ngPassword";

    private const string OtherEmail = "grannen@example.com";

    private static (string Key, string Value) On => ("RateLimiting:Enabled", "true");

    [Fact]
    public async Task An_upload_over_the_per_user_hour_limit_is_refused()
    {
        await using var api = await SignedInAsync(On, ("RateLimiting:UploadPermitPerHour", "2"));

        Assert.NotEqual(HttpStatusCode.TooManyRequests, await UploadStatusAsync(api));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await UploadStatusAsync(api));
        Assert.Equal(HttpStatusCode.TooManyRequests, await UploadStatusAsync(api));
    }

    [Fact]
    public async Task A_throttled_upload_carries_the_shared_rate_limit_error_code()
    {
        await using var api = await SignedInAsync(On, ("RateLimiting:UploadPermitPerHour", "1"));

        (await UploadAsync(api)).Dispose();

        using var refused = await UploadAsync(api);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("rate_limit.exceeded", await AuthApiHarness.ErrorCodeAsync(refused));
        Assert.True(refused.Headers.RetryAfter?.Delta > TimeSpan.Zero);
    }

    [Fact]
    public async Task An_export_over_the_per_user_hour_limit_is_refused()
    {
        await using var api = await SignedInAsync(On, ("RateLimiting:ExportPermitPerHour", "2"));

        Assert.NotEqual(HttpStatusCode.TooManyRequests, await ExportStatusAsync(api, "/api/export/csv"));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await ExportStatusAsync(api, "/api/export/csv"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await ExportStatusAsync(api, "/api/export/csv"));
    }

    [Fact]
    public async Task The_four_export_routes_and_the_gdpr_export_share_one_budget()
    {
        await using var api = await SignedInAsync(On, ("RateLimiting:ExportPermitPerHour", "3"));

        Assert.NotEqual(HttpStatusCode.TooManyRequests, await ExportStatusAsync(api, "/api/export/csv"));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await ExportStatusAsync(api, "/api/export/xlsx"));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await ExportStatusAsync(api, "/api/export/pdf"));

        Assert.Equal(HttpStatusCode.TooManyRequests, await ExportStatusAsync(api, "/api/export/archive"));

        using var gdpr = await api.GetAsync("/api/me/data-export");
        Assert.Equal(HttpStatusCode.TooManyRequests, gdpr.StatusCode);
    }

    [Fact]
    public async Task The_upload_and_export_budgets_are_separate()
    {
        await using var api = await SignedInAsync(
            On,
            ("RateLimiting:ExportPermitPerHour", "1"),
            ("RateLimiting:UploadPermitPerHour", "1"));

        (await ExportAsync(api, "/api/export/csv")).Dispose();
        Assert.Equal(HttpStatusCode.TooManyRequests, await ExportStatusAsync(api, "/api/export/csv"));

        Assert.NotEqual(HttpStatusCode.TooManyRequests, await UploadStatusAsync(api));
    }

    [Fact]
    public async Task The_limit_is_counted_per_user_and_not_per_address()
    {
        await using var api = await SignedInAsync(On, ("RateLimiting:UploadPermitPerHour", "1"));

        var first = api.AccessToken;

        api.Accounts.Add(OtherEmail, Password, emailVerified: true, KvittonRoles.User);
        using var _ = await api.LoginAsync(OtherEmail, Password);
        var second = api.AccessToken;

        api.AccessToken = first;
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await UploadStatusAsync(api));
        Assert.Equal(HttpStatusCode.TooManyRequests, await UploadStatusAsync(api));

        api.AccessToken = second;
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await UploadStatusAsync(api));
    }

    private static async Task<AuthApiHarness> SignedInAsync(params (string Key, string Value)[] settings)
    {
        var api = await AuthApiHarness.StartAsync(settings);

        api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }

    private static async Task<HttpStatusCode> UploadStatusAsync(AuthApiHarness api)
    {
        using var response = await UploadAsync(api);

        return response.StatusCode;
    }

    private static async Task<HttpResponseMessage> UploadAsync(AuthApiHarness api)
    {
        using var file = new ByteArrayContent([0x01, 0x02, 0x03, 0x04]);

        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");

        using var content = new MultipartFormDataContent { { file, "file", "kvitto.jpg" } };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/receipts")
        {
            Content = content,
        };

        return await api.SendAsync(request);
    }

    private static async Task<HttpStatusCode> ExportStatusAsync(AuthApiHarness api, string route)
    {
        using var response = await ExportAsync(api, route);

        return response.StatusCode;
    }

    private static Task<HttpResponseMessage> ExportAsync(AuthApiHarness api, string route) =>
        api.PostAsync(route);
}
