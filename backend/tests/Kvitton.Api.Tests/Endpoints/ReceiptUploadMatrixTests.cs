using System.Net;
using System.Net.Http.Headers;
using ImageMagick;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.Endpoints;

public class ReceiptUploadMatrixTests
{
    private const string Email = "matris@example.com";
    private const string Password = "Str0ngPassword";

    private const int Created = 201;
    private const int BadRequest = 400;
    private const int PayloadTooLarge = 413;
    private const int UnsupportedMediaType = 415;

    private const string Corrupt = "receipt.file_corrupt";
    private const string TooLarge = "receipt.file_too_large";
    private const string NotSupported = "receipt.file_type_not_supported";

    [Theory]
    [InlineData("photograph", "sample-01.jpg", "image/jpeg", Created, null)]
    [InlineData("photograph-2", "sample-02.jpg", "image/jpeg", Created, null)]
    [InlineData("photograph-3", "sample-03.jpg", "image/jpeg", Created, null)]
    [InlineData("photograph-4", "sample-04.jpg", "image/jpeg", Created, null)]
    [InlineData("photograph-5", "sample-05.jpg", "image/jpeg", Created, null)]
    [InlineData("photograph-6", "sample-06.jpg", "image/jpeg", Created, null)]

    [InlineData("png", "kvitto.png", "image/png", Created, null)]
    [InlineData("heic", "kvitto.heic", "image/heic", Created, null)]

    [InlineData("photograph", "kvitto.png", "image/png", Created, null)]
    [InlineData("photograph", "kvitto.pdf", "application/pdf", Created, null)]
    [InlineData("photograph", "kvitto.exe", "application/octet-stream", Created, null)]
    [InlineData("photograph", "kvitto", "text/plain", Created, null)]
    [InlineData("heic", "kvitto.jpg", "image/jpeg", Created, null)]

    [InlineData("pdf", "kvitto.jpg", "image/jpeg", UnsupportedMediaType, NotSupported)]
    [InlineData("windows-executable", "kvitto.jpg", "image/jpeg", UnsupportedMediaType, NotSupported)]
    [InlineData("zip", "kvitto.png", "image/png", UnsupportedMediaType, NotSupported)]
    [InlineData("svg", "kvitto.png", "image/png", UnsupportedMediaType, NotSupported)]

    [InlineData("gif", "kvitto.gif", "image/gif", UnsupportedMediaType, NotSupported)]
    [InlineData("bmp", "kvitto.bmp", "image/bmp", UnsupportedMediaType, NotSupported)]
    [InlineData("webp", "kvitto.webp", "image/webp", UnsupportedMediaType, NotSupported)]
    [InlineData("postscript", "kvitto.eps", "application/postscript", UnsupportedMediaType, NotSupported)]

    [InlineData("avif", "kvitto.avif", "image/avif", UnsupportedMediaType, NotSupported)]
    [InlineData("mp4", "kvitto.heic", "image/heic", UnsupportedMediaType, NotSupported)]

    [InlineData("nothing-at-all", "kvitto.jpg", "image/jpeg", UnsupportedMediaType, NotSupported)]

    [InlineData("truncated-photograph", "kvitto.jpg", "image/jpeg", BadRequest, Corrupt)]
    [InlineData("truncated-png", "kvitto.png", "image/png", BadRequest, Corrupt)]
    [InlineData("truncated-heic", "kvitto.heic", "image/heic", BadRequest, Corrupt)]
    [InlineData("photograph-with-a-tail", "kvitto.jpg", "image/jpeg", BadRequest, Corrupt)]
    [InlineData("a-png-wearing-a-jpegs-markers", "kvitto.jpg", "image/jpeg", BadRequest, Corrupt)]

    [InlineData("over-the-request-limit", "kvitto.jpg", "image/jpeg", PayloadTooLarge, TooLarge)]
    public async Task The_upload_matrix(
        string payload,
        string fileName,
        string declaredContentType,
        int expectedStatus,
        string? expectedErrorCode)
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(
            api,
            UploadPayloads.Of(payload),
            fileName,
            declaredContentType);

        Assert.Equal(expectedStatus, (int)response.StatusCode);
        Assert.Equal(expectedErrorCode, await AuthApiHarness.ErrorCodeAsync(response));

        if (expectedErrorCode is null)
        {
            Assert.Single(api.Receipts.Added);
            Assert.Single(api.ReceiptImages.Added);
            Assert.Equal(2, api.UnitOfWork.Saves);
        }
        else
        {
            Assert.Empty(api.Receipts.Added);
            Assert.Empty(api.ReceiptImages.Added);
            Assert.Equal(0, api.UnitOfWork.Saves);
        }
    }

    [Theory]
    [InlineData("sample-01.jpg", 1334, 4025)]
    [InlineData("sample-02.jpg", 1259, 3302)]
    [InlineData("sample-03.jpg", 1323, 3652)]
    [InlineData("sample-04.jpg", 1139, 4124)]
    [InlineData("sample-05.jpg", 1216, 3828)]
    [InlineData("sample-06.jpg", 999, 3508)]
    public async Task A_photograph_is_stored_as_it_arrived(string name, int width, int height)
    {
        await using var api = await SignedInAsync();

        var sent = UploadPayloads.Photograph(name);

        using var response = await UploadAsync(api, sent, name, "image/jpeg");

        response.EnsureSuccessStatusCode();

        var stored = Assert.Single(api.ReceiptImages.Added);

        Assert.Equal(sent, stored.Content);
        Assert.Equal("image/jpeg", stored.ContentType);
        Assert.Equal(width, stored.Width);
        Assert.Equal(height, stored.Height);

        Assert.NotNull(stored.Thumbnail);
        Assert.NotEmpty(stored.Thumbnail);
    }

    [Fact]
    public async Task A_heic_is_stored_as_the_jpeg_it_was_converted_into()
    {
        await using var api = await SignedInAsync();

        var sent = UploadPayloads.Heic();

        using var response = await UploadAsync(api, sent, "kvitto.heic", "image/heic");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var stored = Assert.Single(api.ReceiptImages.Added);

        Assert.Equal("image/jpeg", stored.ContentType);
        Assert.NotEqual(sent, stored.Content);
        Assert.Equal([0xFF, 0xD8, 0xFF], stored.Content[..3]);

        Assert.Equal(300, stored.Width);
        Assert.Equal(905, stored.Height);

        using var decoded = new MagickImage(stored.Content);

        Assert.Equal(300u, decoded.Width);
        Assert.Equal(905u, decoded.Height);
    }

    [Theory]
    [InlineData("kvitto.exe", "kvitto.exe")]
    [InlineData("../../../etc/passwd", "passwd")]
    [InlineData("C:\\Windows\\System32\\kvitto.jpg", "kvitto.jpg")]

    [InlineData("<script>alert(1)</script>.jpg", "script.jpg")]

    [InlineData("räksmörgås.jpg", "räksmörgås.jpg")]
    public async Task What_the_upload_called_itself_is_reduced_before_it_is_stored(
        string sent,
        string stored)
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(
            api,
            UploadPayloads.Photograph(UploadPayloads.PhotographNames[0]),
            sent,
            "image/jpeg");

        response.EnsureSuccessStatusCode();

        Assert.Equal(stored, Assert.Single(api.ReceiptImages.Added).OriginalFileName);
    }

    [Fact]
    public void The_committed_photographs_are_inside_the_default_ceilings()
    {
        foreach (var name in UploadPayloads.PhotographNames)
        {
            var length = UploadPayloads.Photograph(name).Length;

            Assert.True(
                length < UploadPayloads.DefaultMaxUploadBytes,
                $"{name} is {length} bytes, over MaxUploadBytes");

            Assert.True(
                length < UploadPayloads.DefaultMaxStoredBytes,
                $"{name} is {length} bytes, over MaxStoredBytes");
        }
    }

    [Fact]
    public async Task A_photograph_over_the_stored_ceiling_is_refused_although_the_request_was_fine()
    {
        var photograph = UploadPayloads.Photograph(UploadPayloads.PhotographNames[0]);
        Assert.InRange(photograph.Length, 2, 10_485_759);

        var limit = (photograph.Length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        await using var api = await SignedInAsync(
            ("ReceiptUpload:MaxUploadBytes", "10485760"),
            ("ReceiptUpload:MaxStoredBytes", limit));

        using var response = await UploadAsync(api, photograph, "kvitto.jpg", "image/jpeg");

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(TooLarge, await AuthApiHarness.ErrorCodeAsync(response));

        Assert.Empty(api.Receipts.Added);
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_photograph_over_the_pixel_ceiling_is_refused_although_the_file_is_small()
    {
        await using var api = await SignedInAsync(("ReceiptUpload:MaxImagePixels", "1000000"));

        using var flat = new MagickImage(MagickColors.White, 1200, 1000);

        var small = flat.ToByteArray(MagickFormat.Png);

        Assert.True(small.Length < 100_000, $"the fixture must be small; it is {small.Length} bytes");

        using var response = await UploadAsync(api, small, "kvitto.png", "image/png");

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(TooLarge, await AuthApiHarness.ErrorCodeAsync(response));

        Assert.Empty(api.Receipts.Added);
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    private static async Task<AuthApiHarness> SignedInAsync(params (string Key, string Value)[] settings)
    {
        var api = await AuthApiHarness.StartAsync(settings);

        api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }

    private static async Task<HttpResponseMessage> UploadAsync(
        AuthApiHarness api,
        byte[] bytes,
        string fileName,
        string declaredContentType)
    {
        var file = new ByteArrayContent(bytes);

        file.Headers.ContentType = new MediaTypeHeaderValue(declaredContentType);

        var content = new MultipartFormDataContent
        {
            { file, "file", fileName },
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri("/api/receipts", UriKind.Relative))
        {
            Content = content,
        };

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", api.AccessToken);

        return await api.Client.SendAsync(request);
    }
}
