using System.IO.Compression;
using System.Text;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Export;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Categories;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Export;

public class ExportReceiptsArchiveTests
{
    private static readonly Guid Owner = Guid.Parse("e1e1e1e1-0000-4000-8000-000000000001");

    private static readonly DateTimeOffset Now = new(2026, 8, 31, 9, 41, 0, TimeSpan.Zero);

    private static readonly CategoryId Groceries =
        new(Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001"));

    private static ReceiptExportRow Receipt(
        ReceiptId? id = null,
        DateOnly? date = null,
        string? merchant = "ICA Maxi",
        CategoryId? categoryId = null,
        bool business = false) =>
        new(
            id ?? ReceiptId.New(),
            date ?? new DateOnly(2026, 8, 12),
            merchant,
            categoryId,
            ReceiptStatus.Confirmed,
            "SEK",
            72.32m,
            8.68m,
            null,
            81.00m,
            business,
            []);

    [Fact]
    public async Task The_archive_is_a_zip_with_a_manifest_at_the_root_that_starts_with_a_utf8_bom()
    {
        var world = new World();

        using var zip = await world.OpenAsync(Request());

        var manifest = zip.GetEntry("manifest.csv");
        Assert.NotNull(manifest);

        using var stream = manifest!.Open();
        var bytes = ReadAll(stream);

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
    }

    [Fact]
    public async Task The_manifest_opens_with_a_header_row()
    {
        var world = new World();

        using var zip = await world.OpenAsync(Request());

        var header = Manifest(zip).Split("\r\n", StringSplitOptions.RemoveEmptyEntries)[0];

        Assert.StartsWith("Kvitto-ID,Bildfil,Inköpsdatum,Butik,Kategori,Status,Valuta,", header);
        Assert.EndsWith(",Delsumma,Moms,Dricks,Totalt,Företagsutlägg", header);
    }

    [Fact]
    public async Task A_receipt_with_a_stored_image_becomes_a_file_under_bilder_named_by_date_shop_and_id()
    {
        var world = new World();

        var id = ReceiptId.New();
        world.Rows = [Receipt(id: id, date: new DateOnly(2026, 8, 12), merchant: "ICA Nära, Torget")];
        world.Images.Put(id, [1, 2, 3, 4], "image/jpeg");

        using var zip = await world.OpenAsync(Request());

        var image = Assert.Single(ImageEntries(zip));

        Assert.StartsWith("bilder/2026-08-12_ica-nara-torget_", image.FullName);
        Assert.EndsWith(".jpg", image.FullName);

        using var stream = image.Open();
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, ReadAll(stream));

        Assert.Contains($",{image.FullName},", Manifest(zip));
    }

    [Fact]
    public async Task A_shop_name_cannot_start_a_formula_in_the_manifest()
    {
        var world = new World();

        world.Rows = [Receipt(id: ReceiptId.New(), merchant: "=1+1")];

        using var zip = await world.OpenAsync(Request());

        Assert.Contains(",'=1+1,", Manifest(zip));
    }

    [Fact]
    public async Task A_png_image_gets_a_png_extension()
    {
        var world = new World();

        var id = ReceiptId.New();
        world.Rows = [Receipt(id: id)];
        world.Images.Put(id, [9, 9], "image/png");

        using var zip = await world.OpenAsync(Request());

        Assert.EndsWith(".png", Assert.Single(ImageEntries(zip)).FullName);
    }

    [Fact]
    public async Task A_receipt_with_no_stored_image_is_a_manifest_row_with_an_empty_bildfil_and_no_file()
    {
        var world = new World();

        var id = ReceiptId.New();
        world.Rows = [Receipt(id: id, merchant: "Circle K")];

        using var zip = await world.OpenAsync(Request());

        Assert.Empty(ImageEntries(zip));

        var row = Manifest(zip).Split("\r\n", StringSplitOptions.RemoveEmptyEntries)[1];

        Assert.StartsWith($"{id.Value},,", row);
        Assert.Contains("Circle K", row);
    }

    [Fact]
    public async Task Every_receipt_with_an_image_gets_its_own_file()
    {
        var world = new World();

        var first = ReceiptId.New();
        var second = ReceiptId.New();
        world.Rows = [Receipt(id: first, merchant: "ICA"), Receipt(id: second, merchant: "ICA")];
        world.Images.Put(first, [1], "image/jpeg");
        world.Images.Put(second, [2], "image/jpeg");

        using var zip = await world.OpenAsync(Request());

        Assert.Equal(2, ImageEntries(zip).Count);
    }

    [Fact]
    public async Task The_category_id_is_resolved_to_its_swedish_name_in_the_manifest()
    {
        var world = new World();

        world.Categories.Categories.Add(Category.CreateSystem(
            Groceries, "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));
        world.Rows = [Receipt(categoryId: Groceries)];

        using var zip = await world.OpenAsync(Request());

        Assert.Contains(",Livsmedel,", Manifest(zip));
    }

    [Fact]
    public async Task The_status_and_category_filter_reach_the_read_model_untouched()
    {
        var world = new World();

        var filter = ReceiptCategoryFilter.For(Groceries);

        using var zip = await world.OpenAsync(
            new ExportReceiptsArchive(Owner, ReceiptStatus.NeedsReview, filter));

        Assert.Equal((Owner, ReceiptStatus.NeedsReview, filter), world.ReadModel.LastRead);
    }

    [Fact]
    public async Task The_image_read_is_scoped_to_the_caller()
    {
        var world = new World();

        var id = ReceiptId.New();
        world.Rows = [Receipt(id: id)];
        world.Images.Put(id, [7], "image/jpeg");
        world.Images.Owner = Guid.Parse("ffffffff-0000-4000-8000-000000000009");

        using var zip = await world.OpenAsync(Request());

        Assert.Equal((id, Owner), Assert.Single(world.Images.Reads));
        Assert.Empty(ImageEntries(zip));
    }

    [Fact]
    public async Task A_caller_with_no_matching_receipts_gets_a_header_only_manifest_and_no_images()
    {
        var world = new World();

        using var zip = await world.OpenAsync(Request());

        Assert.Single(Manifest(zip).Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
        Assert.Empty(ImageEntries(zip));
    }

    [Fact]
    public async Task The_file_name_carries_the_clocks_date_and_the_zip_extension()
    {
        var world = new World();

        var result = await world.ExportAsync(Request());

        Assert.Equal("kvitton-arkiv-2026-08-31.zip", result.Value.FileName);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.ExportAsync(
            new ExportReceiptsArchive(Guid.Empty, null, ReceiptCategoryFilter.Any));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static ExportReceiptsArchive Request() =>
        new(Owner, null, ReceiptCategoryFilter.Any);

    private static List<ZipArchiveEntry> ImageEntries(ZipArchive zip) =>
        [.. zip.Entries.Where(entry => entry.FullName.StartsWith("bilder/", StringComparison.Ordinal))];

    private static string Manifest(ZipArchive zip)
    {
        using var stream = zip.GetEntry("manifest.csv")!.Open();

        return new StreamReader(stream, Encoding.UTF8).ReadToEnd();
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);

        return buffer.ToArray();
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IReceiptExportReadModel>(ReadModel);
            services.AddSingleton<IReceiptImageStore>(Images);
            services.AddSingleton<Kvitton.Application.Categories.ICategoryRepository>(Categories);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeExportReadModel ReadModel { get; } = new();

        public FakeImageStore Images { get; } = new();

        public FakeCategoryRepository Categories { get; } = new();

        public IReadOnlyList<ReceiptExportRow> Rows
        {
            get => ReadModel.Rows;
            set => ReadModel.Rows = value;
        }

        public async Task<ZipArchive> OpenAsync(
            ExportReceiptsArchive request,
            CancellationToken cancellationToken = default)
        {
            var result = await ExportAsync(request, cancellationToken);

            return new ZipArchive(new MemoryStream(result.Value.Bytes), ZipArchiveMode.Read);
        }

        public Task<Result<ReceiptArchiveExport>> ExportAsync(
            ExportReceiptsArchive request,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(request, cancellationToken);
    }

    private sealed class FakeExportReadModel : IReceiptExportReadModel
    {
        public IReadOnlyList<ReceiptExportRow> Rows { get; set; } = [];

        public (Guid UserId, ReceiptStatus? Status, ReceiptCategoryFilter Category)? LastRead
        {
            get;
            private set;
        }

        public Task<IReadOnlyList<ReceiptExportRow>> ReadForExportAsync(
            Guid userId,
            ReceiptStatus? status,
            ReceiptCategoryFilter category,
            CancellationToken cancellationToken = default)
        {
            LastRead = (userId, status, category);

            return Task.FromResult(Rows);
        }
    }

    private sealed class FakeImageStore : IReceiptImageStore
    {
        private readonly Dictionary<ReceiptId, (byte[] Content, string ContentType)> _blobs = [];

        public Guid? Owner { get; set; }

        public List<(ReceiptId ReceiptId, Guid UserId)> Reads { get; } = [];

        public void Put(ReceiptId id, byte[] content, string contentType) =>
            _blobs[id] = (content, contentType);

        public void Add(NewReceiptImage image) => throw new NotSupportedException();

        public Task<ReceiptImageContent?> OpenAsync(
            ReceiptId receiptId,
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            Reads.Add((receiptId, userId));

            if ((Owner is { } owner && owner != userId) ||
                !_blobs.TryGetValue(receiptId, out var blob))
            {
                return Task.FromResult<ReceiptImageContent?>(null);
            }

            return Task.FromResult<ReceiptImageContent?>(new ReceiptImageContent(
                new MemoryStream(blob.Content, writable: false),
                blob.ContentType,
                blob.Content.Length,
                FileHash.Compute(blob.Content)));
        }

        public Task<ReceiptImageContent?> OpenThumbnailAsync(
            ReceiptId receiptId,
            Guid userId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
