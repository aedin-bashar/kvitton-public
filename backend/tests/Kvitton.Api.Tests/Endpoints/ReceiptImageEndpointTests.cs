using System.Net;
using System.Net.Http.Headers;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ReceiptImageEndpointTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly byte[] FullImage = "kvitto: hela bilden"u8.ToArray();
    private static readonly byte[] ThumbnailImage = "kvitto: miniatyren"u8.ToArray();

    private static readonly FileHash Hash = FileHash.Compute(FullImage);

    private static readonly Guid ReceiptGuid = Guid.Parse("6a3f1c14-9b2e-4a77-8f01-2c9d5e6b7a30");

    private static string ImageRoute => $"/api/receipts/{ReceiptGuid}/image";

    private static string ThumbnailRoute => $"/api/receipts/{ReceiptGuid}/thumbnail";

    [Fact]
    public async Task The_image_comes_back_as_the_bytes_that_were_stored()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(ImageRoute);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(FullImage, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task The_thumbnail_comes_from_the_thumbnail_and_the_image_from_the_image()
    {
        await using var api = await SignedInAsync();

        using (var thumbnail = await api.GetAsync(ThumbnailRoute))
        {
            Assert.Equal(ThumbnailImage, await thumbnail.Content.ReadAsByteArrayAsync());
        }

        using (var image = await api.GetAsync(ImageRoute))
        {
            Assert.Equal(FullImage, await image.Content.ReadAsByteArrayAsync());
        }

        var reads = api.ReceiptImages.Reads;

        Assert.Equal(2, reads.Count);
        Assert.Equal((new ReceiptId(ReceiptGuid), true), (reads[0].ReceiptId, reads[0].Thumbnail));
        Assert.Equal((new ReceiptId(ReceiptGuid), false), (reads[1].ReceiptId, reads[1].Thumbnail));
    }

    [Fact]
    public async Task The_read_is_made_for_the_caller_in_the_token()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var account = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        Serve(api);

        (await api.GetAsync(ImageRoute)).Dispose();

        var read = Assert.Single(api.ReceiptImages.Reads);

        Assert.Equal(account.Id, read.UserId);
        Assert.Equal(new ReceiptId(ReceiptGuid), read.ReceiptId);
    }

    [Fact]
    public async Task The_etag_is_the_hash_of_the_stored_image()
    {
        await using var api = await SignedInAsync();

        using var image = await api.GetAsync(ImageRoute);
        using var thumbnail = await api.GetAsync(ThumbnailRoute);

        var expected = $"\"{Hash.ToHex()}\"";

        Assert.Equal(expected, image.Headers.ETag?.ToString());
        Assert.Equal(expected, thumbnail.Headers.ETag?.ToString());

        Assert.False(image.Headers.ETag?.IsWeak);
    }

    [Fact]
    public async Task The_image_is_cached_privately_and_for_a_long_time()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(ImageRoute);

        var cacheControl = response.Headers.CacheControl;

        Assert.True(cacheControl?.Private);
        Assert.False(cacheControl?.Public);
        Assert.Equal(TimeSpan.FromDays(365), cacheControl?.MaxAge);
        Assert.Contains("immutable", cacheControl?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_image_is_served_inline_sandboxed_and_not_sniffable()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(ImageRoute);

        var disposition = response.Content.Headers.ContentDisposition;

        Assert.Equal("inline", disposition?.DispositionType);
        Assert.Null(disposition?.FileName);
        Assert.Null(disposition?.FileNameStar);

        Assert.Equal(
            "default-src 'none'; sandbox",
            Assert.Single(response.Headers.GetValues("Content-Security-Policy")));

        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task A_caller_that_already_has_the_bytes_gets_304_and_no_body()
    {
        await using var api = await SignedInAsync();

        using var first = await api.GetAsync(ImageRoute);

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ImageRoute, UriKind.Relative));

        request.Headers.IfNoneMatch.Add(first.Headers.ETag!);

        using var second = await api.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotModified, second.StatusCode);
        Assert.Empty(await second.Content.ReadAsByteArrayAsync());

        Assert.True(second.Headers.CacheControl?.Private);
        Assert.Equal(first.Headers.ETag, second.Headers.ETag);
    }

    [Fact]
    public async Task A_caller_holding_different_bytes_gets_the_image()
    {
        await using var api = await SignedInAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ImageRoute, UriKind.Relative));

        request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue($"\"{new string('0', FileHash.HexLength)}\""));

        using var response = await api.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(FullImage, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task The_stream_is_disposed_after_the_response()
    {
        await using var api = await SignedInAsync();

        using var first = await api.GetAsync(ImageRoute);

        Assert.True(api.ReceiptImages.LastStream?.Disposed);

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ImageRoute, UriKind.Relative));

        request.Headers.IfNoneMatch.Add(first.Headers.ETag!);

        using var notModified = await api.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
        Assert.True(api.ReceiptImages.LastStream?.Disposed);
    }

    [Fact]
    public async Task An_image_the_caller_does_not_own_is_not_found()
    {
        await using var api = await SignedInAsync();

        api.ReceiptImages.Image = null;

        using var response = await api.GetAsync(ImageRoute);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("receipt.not_found", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_image_stored_without_a_thumbnail_answers_the_same_as_no_receipt_at_all()
    {
        await using var api = await SignedInAsync();

        api.ReceiptImages.Thumbnail = null;

        using var missing = await api.GetAsync(ThumbnailRoute);

        api.ReceiptImages.Image = null;

        using var stranger = await api.GetAsync(ImageRoute);

        Assert.Equal(stranger.StatusCode, missing.StatusCode);

        Assert.Equal(await WithoutTraceIdAsync(stranger), await WithoutTraceIdAsync(missing));
    }

    [Fact]
    public async Task The_empty_id_is_not_found_rather_than_a_failure()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/receipts/{Guid.Empty}/image");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("receipt.not_found", await AuthApiHarness.ErrorCodeAsync(response));

        Assert.Empty(api.ReceiptImages.Reads);
    }

    [Fact]
    public async Task An_id_that_is_not_a_guid_does_not_reach_the_endpoint()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/receipts/inte-ett-id/image");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(api.ReceiptImages.Reads);
    }

    private static async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        Serve(api);

        return api;
    }

    private static async Task<string> WithoutTraceIdAsync(HttpResponseMessage response)
    {
        using var document = await AuthApiHarness.ReadJsonAsync(response);

        return string.Join(
            '\n',
            document.RootElement
                .EnumerateObject()
                .Where(property => !string.Equals(property.Name, "traceId", StringComparison.Ordinal))
                .Select(property => $"{property.Name}={property.Value}"));
    }

    private static void Serve(AuthApiHarness api)
    {
        api.ReceiptImages.Image = new StoredBytes(FullImage, "image/jpeg", Hash);
        api.ReceiptImages.Thumbnail = new StoredBytes(ThumbnailImage, "image/jpeg", Hash);
    }
}
