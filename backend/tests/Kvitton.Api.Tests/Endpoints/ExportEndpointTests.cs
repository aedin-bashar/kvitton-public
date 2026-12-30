using System.IO.Compression;
using System.Net;
using System.Text;
using ClosedXML.Excel;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Export;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ExportEndpointTests
{
    private const string Email = "exportisse@example.com";
    private const string Password = "Str0ngPassword";
    private const char Bom = '﻿';

    private Guid _owner;

    private static ReceiptExportRow Row(string merchant) =>
        new(
            ReceiptId.New(),
            new DateOnly(2026, 8, 12),
            merchant,
            null,
            ReceiptStatus.Confirmed,
            "SEK",
            72.32m,
            8.68m,
            null,
            81.00m,
            IsBusinessExpense: false,
            [new ReceiptExportItemRow(0, "Kaffe", 1m, 25.50m, 25.50m, 12.00m, null)]);

    [Fact]
    public async Task The_export_comes_back_as_a_csv_attachment_with_a_utf8_bom()
    {
        await using var api = await SignedInAsync();

        api.ReceiptExport.Rows = [Row("Espresso House")];

        using var response = await api.PostAsync("/api/export/csv");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Contains(
            "kvitton-export-",
            response.Content.Headers.ContentDisposition?.ToString() ?? string.Empty);

        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);

        var text = Encoding.UTF8.GetString(bytes);

        Assert.Contains("Espresso House", text);
        Assert.Contains("Kaffe", text);
    }

    [Fact]
    public async Task An_empty_match_is_a_header_only_file()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/export/csv");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var text = Encoding.UTF8
            .GetString(await response.Content.ReadAsByteArrayAsync())
            .TrimStart(Bom);

        Assert.Single(text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith("Kvitto-ID,", text);
    }

    [Fact]
    public async Task The_status_and_category_in_the_body_reach_the_read_model()
    {
        await using var api = await SignedInAsync();

        var categoryId = Guid.Parse("bbbbbbbb-0000-4000-8000-000000000001");

        using var response = await api.PostAsync(
            "/api/export/csv",
            new { status = "NeedsReview", category = categoryId.ToString() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var (user, status, filter) = api.ReceiptExport.LastRead!.Value;

        Assert.Equal(_owner, user);
        Assert.Equal(ReceiptStatus.NeedsReview, status);
        Assert.Equal(ReceiptCategoryFilter.For(new CategoryId(categoryId)), filter);
    }

    [Fact]
    public async Task A_body_with_no_filter_exports_every_status_and_category()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/export/csv");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var (_, status, filter) = api.ReceiptExport.LastRead!.Value;

        Assert.Null(status);
        Assert.Equal(ReceiptCategoryFilterKind.Any, filter.Kind);
    }

    [Fact]
    public async Task A_body_whose_status_is_not_a_status_name_is_refused()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/export/csv", new { status = "42" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.ReceiptExport.LastRead);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync("/api/export/csv");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_xlsx_export_comes_back_as_a_workbook_attachment()
    {
        await using var api = await SignedInAsync();

        api.ReceiptExport.Rows = [Row("Espresso House")];

        using var response = await api.PostAsync("/api/export/xlsx");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        var disposition = response.Content.Headers.ContentDisposition?.ToString() ?? string.Empty;

        Assert.Contains("kvitton-export-", disposition);
        Assert.Contains(".xlsx", disposition);

        using var workbook = new XLWorkbook(
            new MemoryStream(await response.Content.ReadAsByteArrayAsync()));

        Assert.Equal("Espresso House", workbook.Worksheet("Kvitton").Cell(2, 3).GetString());
        Assert.Equal("Kaffe", workbook.Worksheet("Rader").Cell(2, 3).GetString());
    }

    [Fact]
    public async Task An_empty_xlsx_match_is_a_header_only_workbook()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/export/xlsx");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var workbook = new XLWorkbook(
            new MemoryStream(await response.Content.ReadAsByteArrayAsync()));

        Assert.Single(workbook.Worksheet("Kvitton").RowsUsed());
        Assert.Equal("Kvitto-ID", workbook.Worksheet("Kvitton").Cell(1, 1).GetString());
    }

    [Fact]
    public async Task The_status_and_category_in_the_xlsx_body_reach_the_read_model()
    {
        await using var api = await SignedInAsync();

        var categoryId = Guid.Parse("bbbbbbbb-0000-4000-8000-000000000001");

        using var response = await api.PostAsync(
            "/api/export/xlsx",
            new { status = "NeedsReview", category = categoryId.ToString() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var (user, status, filter) = api.ReceiptExport.LastRead!.Value;

        Assert.Equal(_owner, user);
        Assert.Equal(ReceiptStatus.NeedsReview, status);
        Assert.Equal(ReceiptCategoryFilter.For(new CategoryId(categoryId)), filter);
    }

    [Fact]
    public async Task A_body_whose_status_is_not_a_status_name_is_refused_on_the_xlsx_route()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/export/xlsx", new { status = "42" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.ReceiptExport.LastRead);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_on_the_xlsx_route()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync("/api/export/xlsx");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_pdf_report_comes_back_as_a_pdf_attachment()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync(
            "/api/export/pdf",
            new { from = "2026-07-01", to = "2026-07-31" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);

        var disposition = response.Content.Headers.ContentDisposition?.ToString() ?? string.Empty;

        Assert.Contains("kvitton-periodrapport-2026-07-01_2026-07-31.pdf", disposition);

        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes[..5]));
    }

    [Fact]
    public async Task The_period_in_the_pdf_body_reaches_the_insight_reads()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync(
            "/api/export/pdf",
            new { from = "2026-05-01", to = "2026-05-31" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(
            (_owner, new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31), false),
            api.VatInsights.LastReceiptsRead);
    }

    [Fact]
    public async Task A_pdf_body_with_no_period_still_produces_a_report()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/export/pdf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("kvitton-periodrapport-alla.pdf", response.Content.Headers.ContentDisposition?.ToString() ?? string.Empty);
        Assert.Null(api.VatInsights.LastReceiptsRead);
    }

    [Fact]
    public async Task A_pdf_body_whose_date_is_not_a_date_is_refused()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/export/pdf", new { from = "juli" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.VatInsights.LastReceiptsRead);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_on_the_pdf_route()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync("/api/export/pdf");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_archive_comes_back_as_a_zip_with_a_manifest_and_the_images()
    {
        await using var api = await SignedInAsync();

        api.ReceiptExport.Rows = [Row("Espresso House")];
        api.ReceiptImages.Image = new StoredBytes(
            [1, 2, 3, 4],
            "image/jpeg",
            FileHash.Compute([1, 2, 3, 4]));

        using var response = await api.PostAsync("/api/export/archive");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);

        var disposition = response.Content.Headers.ContentDisposition?.ToString() ?? string.Empty;

        Assert.Contains("kvitton-arkiv-", disposition);
        Assert.Contains(".zip", disposition);

        using var zip = new ZipArchive(
            new MemoryStream(await response.Content.ReadAsByteArrayAsync()),
            ZipArchiveMode.Read);

        var manifest = zip.GetEntry("manifest.csv");
        Assert.NotNull(manifest);

        using var manifestStream = manifest!.Open();
        var text = new StreamReader(manifestStream, Encoding.UTF8).ReadToEnd();
        Assert.Contains("Espresso House", text);

        var image = Assert.Single(ImageEntries(zip));
        Assert.EndsWith(".jpg", image.FullName);
    }

    [Fact]
    public async Task An_empty_archive_match_is_a_manifest_only_zip()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/export/archive");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var zip = new ZipArchive(
            new MemoryStream(await response.Content.ReadAsByteArrayAsync()),
            ZipArchiveMode.Read);

        Assert.NotNull(zip.GetEntry("manifest.csv"));
        Assert.Empty(ImageEntries(zip));
    }

    private static List<ZipArchiveEntry> ImageEntries(ZipArchive zip) =>
        [.. zip.Entries.Where(entry => entry.FullName.StartsWith("bilder/", StringComparison.Ordinal))];

    [Fact]
    public async Task The_status_and_category_in_the_archive_body_reach_the_read_model()
    {
        await using var api = await SignedInAsync();

        var categoryId = Guid.Parse("bbbbbbbb-0000-4000-8000-000000000001");

        using var response = await api.PostAsync(
            "/api/export/archive",
            new { status = "NeedsReview", category = categoryId.ToString() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var (user, status, filter) = api.ReceiptExport.LastRead!.Value;

        Assert.Equal(_owner, user);
        Assert.Equal(ReceiptStatus.NeedsReview, status);
        Assert.Equal(ReceiptCategoryFilter.For(new CategoryId(categoryId)), filter);
    }

    [Fact]
    public async Task A_body_whose_status_is_not_a_status_name_is_refused_on_the_archive_route()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/export/archive", new { status = "42" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.ReceiptExport.LastRead);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_on_the_archive_route()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync("/api/export/archive");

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
