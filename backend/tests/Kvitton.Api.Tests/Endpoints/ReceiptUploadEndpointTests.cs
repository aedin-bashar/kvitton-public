using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ImageMagick;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ReceiptUploadEndpointTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task A_photograph_is_stored_and_comes_back_queued()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(api, Jpeg(900, 1600), "kvitto.jpg");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var id = document.RootElement.GetProperty("id").GetGuid();

        Assert.Equal(nameof(ReceiptStatus.Queued), document.RootElement.GetProperty("status").GetString());

        var receipt = Assert.Single(api.Receipts.Added);

        Assert.Equal(id, receipt.Id.Value);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);

        Assert.Equal(2, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task The_receipt_belongs_to_the_caller_in_the_token()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var account = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        using var response = await UploadAsync(api, Jpeg(400, 600), "kvitto.jpg");

        response.EnsureSuccessStatusCode();

        Assert.Equal(account.Id, Assert.Single(api.Receipts.Added).UserId);
    }

    [Fact]
    public async Task A_jpeg_is_stored_exactly_as_it_arrived()
    {
        await using var api = await SignedInAsync();

        var sent = Jpeg(640, 960);

        using var response = await UploadAsync(api, sent, "kvitto.jpg");

        response.EnsureSuccessStatusCode();

        var stored = Assert.Single(api.ReceiptImages.Added);

        Assert.Equal(sent, stored.Content);
        Assert.Equal("image/jpeg", stored.ContentType);
    }

    [Fact]
    public async Task What_is_stored_carries_the_dimensions_the_picture_displays_at()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(api, Jpeg(600, 900), "kvitto.jpg");

        response.EnsureSuccessStatusCode();

        var stored = Assert.Single(api.ReceiptImages.Added);

        Assert.Equal(600, stored.Width);
        Assert.Equal(900, stored.Height);

        Assert.NotNull(stored.Thumbnail);
        Assert.NotEmpty(stored.Thumbnail);
    }

    [Fact]
    public async Task The_response_points_at_where_the_receipt_will_be_readable()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(api, Jpeg(400, 600), "kvitto.jpg");

        var id = Assert.Single(api.Receipts.Added).Id.Value;

        Assert.Equal($"/api/receipts/{id}", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task A_png_is_accepted_and_stored_as_a_png()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(api, Png(400, 600), "kvitto.png");

        response.EnsureSuccessStatusCode();

        Assert.Equal("image/png", Assert.Single(api.ReceiptImages.Added).ContentType);
    }

    [Fact]
    public async Task Two_uploads_are_two_receipts()
    {
        await using var api = await SignedInAsync();

        (await UploadAsync(api, Jpeg(400, 600), "en.jpg")).Dispose();
        (await UploadAsync(api, Jpeg(500, 700), "två.jpg")).Dispose();

        Assert.Equal(2, api.Receipts.Added.Count);
        Assert.Equal(2, api.ReceiptImages.Added.Count);
        Assert.Equal(4, api.UnitOfWork.Saves);
    }

    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("application/pdf")]
    [InlineData("application/octet-stream")]
    [InlineData("text/plain")]
    public async Task A_jpeg_is_accepted_whatever_the_upload_says_it_is(string declared)
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(api, Jpeg(400, 600), "kvitto.bin", declared);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task A_pdf_dressed_as_a_jpeg_is_still_refused()
    {
        await using var api = await SignedInAsync();

        var pdf = "%PDF-1.7\n%âãÏÓ\n"u8.ToArray();

        using var response = await UploadAsync(api, pdf, "kvitto.jpg", "image/jpeg");

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("receipt.file_type_not_supported", await AuthApiHarness.ErrorCodeAsync(response));

        Assert.Empty(api.Receipts.Added);
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_photograph_whose_upload_was_cut_short_is_refused_as_corrupt()
    {
        await using var api = await SignedInAsync();

        var whole = Jpeg(600, 900);

        using var response = await UploadAsync(api, whole[..(whole.Length / 2)], "kvitto.jpg");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("receipt.file_corrupt", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_upload_over_the_request_limit_is_refused()
    {
        await using var api = await SignedInAsync(("ReceiptUpload:MaxUploadBytes", "65536"));

        var large = Jpeg(2400, 3200);

        Assert.True(large.Length > 65_536, $"the fixture must exceed the limit; it is {large.Length} bytes");

        using var response = await UploadAsync(api, large, "kvitto.jpg");

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("receipt.file_too_large", await AuthApiHarness.ErrorCodeAsync(response));

        Assert.Empty(api.Receipts.Added);
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_image_over_the_stored_limit_is_refused_although_the_request_was_fine()
    {
        await using var api = await SignedInAsync(
            ("ReceiptUpload:MaxUploadBytes", "10485760"),
            ("ReceiptUpload:MaxStoredBytes", "65536"));

        var large = Jpeg(2400, 3200);

        Assert.True(large.Length is > 65_536 and < 10_485_760);

        using var response = await UploadAsync(api, large, "kvitto.jpg");

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("receipt.file_too_large", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task The_limits_come_from_configuration_rather_than_from_a_constant()
    {
        var picture = Jpeg(2400, 3200);

        await using (var tight = await SignedInAsync(("ReceiptUpload:MaxUploadBytes", "65536")))
        {
            using var refused = await UploadAsync(tight, picture, "kvitto.jpg");

            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, refused.StatusCode);
        }

        await using var generous = await SignedInAsync();

        using var accepted = await UploadAsync(generous, picture, "kvitto.jpg");

        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
    }

    [Fact]
    public async Task An_image_the_caller_already_has_is_refused_with_the_receipt_they_have()
    {
        await using var api = await SignedInAsync();

        var existing = new ExactDuplicateMatch(
            ReceiptId.New(),
            ReceiptStatus.Confirmed,
            new DateTimeOffset(2026, 6, 12, 14, 5, 0, TimeSpan.Zero));

        api.Receipts.Duplicate = existing;

        using var response = await UploadAsync(api, Jpeg(400, 600), "kvitto.jpg");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("receipt.duplicate_exact", await AuthApiHarness.ErrorCodeAsync(response));

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var match = document.RootElement.GetProperty("match");

        Assert.Equal(existing.Id.Value, match.GetProperty("receiptId").GetGuid());

        Assert.Equal(nameof(ReceiptStatus.Confirmed), match.GetProperty("status").GetString());
        Assert.Equal(existing.UploadedAtUtc, match.GetProperty("uploadedAtUtc").GetDateTimeOffset());

        Assert.Empty(api.Receipts.Added);
        Assert.Empty(api.ReceiptImages.Added);
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task The_duplicate_lookup_asks_about_the_stored_bytes_and_the_signed_in_user()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var account = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        var sent = Jpeg(400, 600);

        using var response = await UploadAsync(api, sent, "kvitto.jpg");

        response.EnsureSuccessStatusCode();

        var lookup = Assert.NotNull(api.Receipts.LastDuplicateLookup);

        Assert.Equal(FileHash.Compute(sent), lookup.Hash);
        Assert.Equal(account.Id, lookup.UserId);
    }

    [Fact]
    public async Task The_override_stores_the_copy_and_records_what_it_is_a_copy_of()
    {
        await using var api = await SignedInAsync();

        var existing = new ExactDuplicateMatch(
            ReceiptId.New(),
            ReceiptStatus.NeedsReview,
            DateTimeOffset.UtcNow.AddDays(-1));

        api.Receipts.Duplicate = existing;

        using var response = await UploadAsync(
            api,
            Jpeg(400, 600),
            "kvitto.jpg",
            query: "?allowDuplicate=true");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var stored = Assert.Single(api.Receipts.Added);
        var flag = Assert.Single(api.DuplicateFlags.Added);

        Assert.Equal(stored.Id, flag.ReceiptId);
        Assert.Equal(existing.Id, flag.MatchedReceiptId);
        Assert.Equal(DuplicateMatchKind.ExactHash, flag.Kind);
        Assert.Equal(DuplicateResolution.KeptBoth, flag.Resolution);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?allowDuplicate=false")]
    public async Task An_upload_without_the_override_is_still_blocked(string query)
    {
        await using var api = await SignedInAsync();

        api.Receipts.Duplicate = new ExactDuplicateMatch(
            ReceiptId.New(),
            ReceiptStatus.Confirmed,
            DateTimeOffset.UtcNow.AddDays(-3));

        using var response = await UploadAsync(api, Jpeg(400, 600), "kvitto.jpg", query: query);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(api.DuplicateFlags.Added);
    }

    [Fact]
    public async Task A_refusal_that_is_not_a_duplicate_carries_no_match()
    {
        await using var api = await SignedInAsync();

        var pdf = "%PDF-1.7\n%âãÏÓ\n"u8.ToArray();

        using var response = await UploadAsync(api, pdf, "kvitto.jpg");

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.False(document.RootElement.TryGetProperty("match", out _));
    }

    [Fact]
    public async Task Latitude_and_longitude_form_fields_are_stored_on_the_receipt()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(
            api,
            Jpeg(400, 600),
            "kvitto.jpg",
            latitude: "59.3293",
            longitude: "18.0686");

        response.EnsureSuccessStatusCode();

        var receipt = Assert.Single(api.Receipts.Added);

        Assert.Equal(59.3293m, receipt.Latitude);
        Assert.Equal(18.0686m, receipt.Longitude);
        Assert.Equal(ReceiptLocationSource.DeviceGps, receipt.LocationSource);
    }

    [Fact]
    public async Task An_upload_with_no_coordinate_fields_stores_no_location()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(api, Jpeg(400, 600), "kvitto.jpg");

        response.EnsureSuccessStatusCode();

        Assert.Null(Assert.Single(api.Receipts.Added).LocationSource);
    }

    [Fact]
    public async Task A_coordinate_field_that_is_not_a_number_is_refused()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(
            api,
            Jpeg(400, 600),
            "kvitto.jpg",
            latitude: "north-ish",
            longitude: "18.0686");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.Receipts.Added);
    }

    [Fact]
    public async Task A_coordinate_outside_its_range_is_refused()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(
            api,
            Jpeg(400, 600),
            "kvitto.jpg",
            latitude: "95",
            longitude: "18.0686");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.Receipts.Added);
    }

    [Fact]
    public async Task One_coordinate_field_without_the_other_is_refused()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(
            api,
            Jpeg(400, 600),
            "kvitto.jpg",
            latitude: "59.3293");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.Receipts.Added);
    }

    [Fact]
    public async Task A_multipart_request_with_no_file_in_it_is_refused()
    {
        await using var api = await SignedInAsync();

        using var content = new MultipartFormDataContent
        {
            { new StringContent("kvitto"), "note" },
        };

        using var response = await SendAsync(api, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_json_body_is_refused_rather_than_read_as_a_form()
    {
        await using var api = await SignedInAsync();

        using var content = JsonContent.Create(new { file = "kvitto.jpg" });

        using var response = await SendAsync(api, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task The_file_part_may_be_called_anything()
    {
        await using var api = await SignedInAsync();

        using var file = new ByteArrayContent(Jpeg(400, 600));

        using var content = new MultipartFormDataContent
        {
            { file, "photo", "kvitto.jpg" },
        };

        using var response = await SendAsync(api, content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task The_uploads_own_name_is_reduced_before_it_is_stored()
    {
        await using var api = await SignedInAsync();

        using var response = await UploadAsync(api, Jpeg(400, 600), "../../etc/passwd");

        response.EnsureSuccessStatusCode();

        Assert.Equal("passwd", Assert.Single(api.ReceiptImages.Added).OriginalFileName);
    }

    private static async Task<AuthApiHarness> SignedInAsync(params (string Key, string Value)[] settings)
    {
        var api = await AuthApiHarness.StartAsync(settings);

        api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }

    private static Task<HttpResponseMessage> UploadAsync(
        AuthApiHarness api,
        byte[] bytes,
        string fileName,
        string contentType = "image/jpeg",
        string query = "",
        string? latitude = null,
        string? longitude = null)
    {
        var file = new ByteArrayContent(bytes);

        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        var content = new MultipartFormDataContent
        {
            { file, "file", fileName },
        };

        if (latitude is not null)
        {
            content.Add(new StringContent(latitude), "latitude");
        }

        if (longitude is not null)
        {
            content.Add(new StringContent(longitude), "longitude");
        }

        return SendAsync(api, content, query);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        AuthApiHarness api,
        HttpContent content,
        string query = "")
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri("/api/receipts" + query, UriKind.Relative))
        {
            Content = content,
        };

        if (api.AccessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", api.AccessToken);
        }

        return await api.Client.SendAsync(request);
    }

    private static byte[] Jpeg(uint width, uint height) => Draw(width, height, MagickFormat.Jpeg);

    private static byte[] Png(uint width, uint height) => Draw(width, height, MagickFormat.Png);

    private static byte[] Draw(uint width, uint height, MagickFormat format)
    {
        using var image = new MagickImage(MagickColors.White, width, height);

        image.AddNoise(NoiseType.Uniform);

        return image.ToByteArray(format);
    }
}
