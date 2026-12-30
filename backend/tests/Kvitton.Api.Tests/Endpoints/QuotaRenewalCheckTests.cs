using System.Net;
using System.Net.Http.Headers;
using ImageMagick;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class QuotaRenewalCheckTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task An_upload_runs_the_renewal_check()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(api, Jpeg(), "kvitto.jpg");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Single(api.QuotaRenewal.Checks);
    }

    [Fact]
    public async Task The_receipt_list_runs_the_renewal_check()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/receipts");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(api.QuotaRenewal.Checks);
    }

    [Fact]
    public async Task The_quota_endpoint_runs_the_renewal_check()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/receipts");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(api.QuotaRenewal.Checks);
    }

    [Fact]
    public async Task Reading_one_receipt_does_not_run_the_renewal_check()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/receipts/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(api.QuotaRenewal.Checks);
    }

    [Fact]
    public async Task A_list_refused_by_validation_is_never_checked()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/receipts?pageSize=500");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
        Assert.Empty(api.QuotaRenewal.Checks);
    }

    [Fact]
    public async Task An_upload_whose_check_fails_is_not_stored()
    {
        await using var api = await SignedInAsync();

        api.QuotaRenewal.Fails = new InvalidOperationException("the ledger is unreachable");

        using var response = await UploadAsync(api, Jpeg(), "kvitto.jpg");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal("internal.error", document.RootElement.GetProperty("errorCode").GetString());

        Assert.Empty(api.Receipts.Added);
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task The_check_is_made_with_the_hosts_own_clock()
    {
        await using var api = await SignedInAsync();

        var before = DateTimeOffset.UtcNow;

        using var response = await api.GetAsync("/api/receipts");

        var instant = Assert.Single(api.QuotaRenewal.Checks);

        Assert.InRange(instant, before.AddSeconds(-1), DateTimeOffset.UtcNow.AddSeconds(1));
    }

    private static async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }

    private static Task<HttpResponseMessage> UploadAsync(
        AuthApiHarness api,
        byte[] bytes,
        string fileName)
    {
        var file = new ByteArrayContent(bytes);

        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");

        var content = new MultipartFormDataContent
        {
            { file, "file", fileName },
        };

        return SendAsync(api, content);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        AuthApiHarness api,
        MultipartFormDataContent content)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/receipts")
        {
            Content = content,
        };

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", api.AccessToken);

        return await api.Client.SendAsync(request);
    }

    private static byte[] Jpeg() => UploadPayloads.Draw(400, 600, MagickFormat.Jpeg);
}
