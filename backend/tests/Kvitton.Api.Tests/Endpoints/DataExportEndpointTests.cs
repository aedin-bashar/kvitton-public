using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Export;
using Kvitton.Application.Identity;
using Kvitton.Application.Profile;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class DataExportEndpointTests
{
    private const string Email = "mina-uppgifter@example.com";
    private const string Password = "Str0ngPassword";

    private Guid _owner;

    private static ReceiptExportRow Row(string merchant) =>
        new(
            ReceiptId.New(),
            new DateOnly(2026, 8, 12),
            merchant,
            null,
            ReceiptStatus.NeedsReview,
            "SEK",
            72.32m,
            8.68m,
            null,
            81.00m,
            IsBusinessExpense: false,
            [new ReceiptExportItemRow(0, "Kaffe", 1m, 25.50m, 25.50m, 12.00m, null)]);

    [Fact]
    public async Task The_export_comes_back_as_a_zip_attachment_with_a_data_json_and_the_images()
    {
        await using var api = await SignedInAsync();

        api.Profiles.Seed(new StoredUserProfile(
            _owner, "Bo", "sv", "SEK", "Höganäs", "SE", null, null, null));
        api.ReceiptExport.Rows = [Row("Espresso House")];
        api.ReceiptImages.Image = new StoredBytes([1, 2, 3, 4], "image/jpeg", FileHash.Compute([1, 2, 3, 4]));

        using var response = await api.GetAsync("/api/me/data-export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);

        var disposition = response.Content.Headers.ContentDisposition?.ToString() ?? string.Empty;
        Assert.Contains("kvitton-mina-uppgifter-", disposition);
        Assert.Contains(".zip", disposition);

        using var zip = new ZipArchive(
            new MemoryStream(await response.Content.ReadAsByteArrayAsync()),
            ZipArchiveMode.Read);

        using var dataStream = zip.GetEntry("data.json")!.Open();
        using var document = JsonDocument.Parse(new StreamReader(dataStream, Encoding.UTF8).ReadToEnd());

        Assert.Equal("kvitton-data-export", document.RootElement.GetProperty("format").GetString());
        Assert.Equal(Email, document.RootElement.GetProperty("account").GetProperty("email").GetString());
        Assert.Equal("Bo", document.RootElement.GetProperty("profile").GetProperty("displayName").GetString());
        Assert.Equal("Espresso House",
            document.RootElement.GetProperty("receipts")[0].GetProperty("merchantName").GetString());

        Assert.Single(ImageEntries(zip));
    }

    [Fact]
    public async Task A_caller_with_nothing_still_gets_a_valid_archive()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/me/data-export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var zip = new ZipArchive(
            new MemoryStream(await response.Content.ReadAsByteArrayAsync()),
            ZipArchiveMode.Read);

        using var dataStream = zip.GetEntry("data.json")!.Open();
        using var document = JsonDocument.Parse(new StreamReader(dataStream, Encoding.UTF8).ReadToEnd());

        Assert.Empty(document.RootElement.GetProperty("receipts").EnumerateArray());
        Assert.Empty(ImageEntries(zip));
    }

    private static List<ZipArchiveEntry> ImageEntries(ZipArchive zip) =>
        [.. zip.Entries.Where(e => e.FullName.StartsWith("bilder/", StringComparison.Ordinal))];

    [Fact]
    public async Task The_reads_are_scoped_to_the_token()
    {
        await using var api = await SignedInAsync();

        api.ReceiptExport.Rows = [Row("ICA")];

        using var response = await api.GetAsync("/api/me/data-export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var (user, status, filter) = api.ReceiptExport.LastRead!.Value;
        Assert.Equal(_owner, user);
        Assert.Null(status);
        Assert.Equal(ReceiptCategoryFilterKind.Any, filter.Kind);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/me/data-export");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        _owner = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User).Id;

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
