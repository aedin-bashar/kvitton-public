using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Export;
using Kvitton.Application.Identity;
using Kvitton.Application.Privacy;
using Kvitton.Application.Profile;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Categories;
using Kvitton.Application.Tests.Profile;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Privacy;

public class ExportMyDataTests
{
    private static readonly Guid Owner = Guid.Parse("f1f1f1f1-0000-4000-8000-000000000001");

    private static readonly DateTimeOffset Now = new(2026, 9, 1, 8, 30, 0, TimeSpan.Zero);

    private static readonly CategoryId GroceriesId =
        new(Guid.Parse("aaaaaaaa-0000-4000-8000-000000000010"));

    private static ReceiptExportRow Receipt(
        ReceiptId? id = null,
        ReceiptStatus status = ReceiptStatus.Confirmed,
        CategoryId? categoryId = null) =>
        new(
            id ?? ReceiptId.New(),
            new DateOnly(2026, 8, 12),
            "ICA Maxi",
            categoryId,
            status,
            "SEK",
            72.32m,
            8.68m,
            null,
            81.00m,
            IsBusinessExpense: false,
            [new ReceiptExportItemRow(0, "Kaffe", 1m, 25.50m, 25.50m, 12.00m, "7310")]);

    [Fact]
    public async Task The_archive_is_a_zip_with_a_data_json_at_the_root()
    {
        var world = new World();

        using var zip = await world.OpenAsync();

        var data = zip.GetEntry("data.json");
        Assert.NotNull(data);

        using var stream = data!.Open();
        Assert.NotEqual(new byte[] { 0xEF, 0xBB, 0xBF }, ReadAll(stream)[..3]);
    }

    [Fact]
    public async Task The_document_carries_the_account_and_the_format_marker()
    {
        var world = new World();
        world.Identity = StubAccountLookup.Returning(Owner, "someone@example.com", emailVerified: true);

        var document = await world.DocumentAsync();

        Assert.Equal("kvitton-data-export", document.RootElement.GetProperty("format").GetString());
        Assert.Equal(1, document.RootElement.GetProperty("version").GetInt32());

        var account = document.RootElement.GetProperty("account");
        Assert.Equal("someone@example.com", account.GetProperty("email").GetString());
        Assert.True(account.GetProperty("emailVerified").GetBoolean());
    }

    [Fact]
    public async Task The_profile_row_is_folded_in()
    {
        var world = new World();
        world.Profiles.Seed(new StoredUserProfile(
            Owner, "Bo", "sv", "SEK", "Höganäs", "SE", 56.2m, 12.55m, Now));

        var document = await world.DocumentAsync();

        var profile = document.RootElement.GetProperty("profile");
        Assert.Equal("Bo", profile.GetProperty("displayName").GetString());
        Assert.Equal("Höganäs", profile.GetProperty("homeCity").GetString());
    }

    [Fact]
    public async Task A_missing_profile_row_is_a_null_profile_not_a_fault()
    {
        var world = new World();

        var document = await world.DocumentAsync();

        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("profile").ValueKind);
    }

    [Fact]
    public async Task Every_receipt_is_exported_whatever_its_status()
    {
        var world = new World();
        world.Rows =
        [
            Receipt(status: ReceiptStatus.Confirmed),
            Receipt(status: ReceiptStatus.NeedsReview),
            Receipt(status: ReceiptStatus.WaitingForQuota),
        ];

        var document = await world.DocumentAsync();

        Assert.Equal(3, document.RootElement.GetProperty("receipts").GetArrayLength());

        Assert.Equal((Owner, (ReceiptStatus?)null), (world.ReadModel.LastRead!.Value.UserId, world.ReadModel.LastRead.Value.Status));
        Assert.Equal(ReceiptCategoryFilterKind.Any, world.ReadModel.LastRead.Value.Category.Kind);
    }

    [Fact]
    public async Task A_receipt_line_carries_its_values()
    {
        var world = new World();
        world.Rows = [Receipt()];

        var document = await world.DocumentAsync();

        var item = document.RootElement
            .GetProperty("receipts")[0]
            .GetProperty("items")[0];

        Assert.Equal("Kaffe", item.GetProperty("description").GetString());
        Assert.Equal(25.50m, item.GetProperty("totalPrice").GetDecimal());
        Assert.Equal("7310", item.GetProperty("productCode").GetString());
    }

    [Fact]
    public async Task A_stored_image_lands_under_bilder_and_the_receipt_points_at_it()
    {
        var world = new World();
        var id = ReceiptId.New();
        world.Rows = [Receipt(id: id)];
        world.Images.Put(id, [1, 2, 3, 4], "image/jpeg");

        using var zip = await world.OpenAsync();

        var image = Assert.Single(ImageEntries(zip));
        Assert.Equal($"bilder/{id.Value:D}.jpg", image.FullName);

        using var stream = image.Open();
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, ReadAll(stream));

        var document = ReadDocument(zip);
        Assert.Equal(
            $"bilder/{id.Value:D}.jpg",
            document.RootElement.GetProperty("receipts")[0].GetProperty("imageFile").GetString());
    }

    [Fact]
    public async Task A_png_image_gets_a_png_extension()
    {
        var world = new World();
        var id = ReceiptId.New();
        world.Rows = [Receipt(id: id)];
        world.Images.Put(id, [9], "image/png");

        using var zip = await world.OpenAsync();

        Assert.EndsWith(".png", Assert.Single(ImageEntries(zip)).FullName);
    }

    [Fact]
    public async Task A_receipt_with_no_stored_image_has_a_null_image_file_and_no_entry()
    {
        var world = new World();
        world.Rows = [Receipt()];

        using var zip = await world.OpenAsync();

        Assert.Empty(ImageEntries(zip));
        Assert.Equal(
            JsonValueKind.Null,
            ReadDocument(zip).RootElement.GetProperty("receipts")[0].GetProperty("imageFile").ValueKind);
    }

    [Fact]
    public async Task The_image_read_is_scoped_to_the_caller()
    {
        var world = new World();
        var id = ReceiptId.New();
        world.Rows = [Receipt(id: id)];
        world.Images.Put(id, [7], "image/jpeg");
        world.Images.Owner = Guid.Parse("dddddddd-0000-4000-8000-000000000009");

        using var zip = await world.OpenAsync();

        Assert.Equal((id, Owner), Assert.Single(world.Images.Reads));
        Assert.Empty(ImageEntries(zip));
    }

    [Fact]
    public async Task The_category_id_is_resolved_to_its_swedish_name()
    {
        var world = new World();
        world.Categories.Categories.Add(Category.CreateSystem(
            GroceriesId, "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));
        world.Rows = [Receipt(categoryId: GroceriesId)];

        var document = await world.DocumentAsync();

        Assert.Equal(
            "Livsmedel",
            document.RootElement.GetProperty("receipts")[0].GetProperty("categoryName").GetString());
    }

    [Fact]
    public async Task Only_the_callers_personal_categories_are_listed()
    {
        var world = new World();
        world.Categories.Categories.Add(Category.CreateSystem(
            GroceriesId, "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));
        world.Categories.Categories.Add(Category.CreatePersonal(
            CategoryId.New(), Owner, "Katt", "Cat", "paw", "#8b5cf6"));

        var document = await world.DocumentAsync();

        var categories = document.RootElement.GetProperty("categories");
        var only = Assert.Single(categories.EnumerateArray());
        Assert.Equal("Katt", only.GetProperty("nameSv").GetString());
    }

    [Fact]
    public async Task The_budgets_and_warranties_are_folded_in()
    {
        var world = new World();
        world.Budgets.Budgets.Add(Budget.Create(
            BudgetId.New(),
            Owner,
            GroceriesId,
            BudgetPeriodType.Monthly,
            Money.From(3000m, "SEK"),
            new DateOnly(2026, 8, 1)));
        world.Warranties.Warranties.Add(WarrantyTracking.Create(
            WarrantyTrackingId.New(),
            Owner,
            ReceiptId.New(),
            null,
            "Kaffebryggare",
            24,
            new DateOnly(2026, 3, 1),
            note: "kvitto i lådan"));

        var document = await world.DocumentAsync();

        var budget = Assert.Single(document.RootElement.GetProperty("budgets").EnumerateArray());
        Assert.Equal(3000m, budget.GetProperty("amountLimit").GetDecimal());

        var warranty = Assert.Single(document.RootElement.GetProperty("warranties").EnumerateArray());
        Assert.Equal("Kaffebryggare", warranty.GetProperty("productName").GetString());
        Assert.Equal("2028-03-01", warranty.GetProperty("expiresOn").GetString());
    }

    [Fact]
    public async Task A_caller_with_nothing_still_gets_a_valid_archive_with_empty_arrays()
    {
        var world = new World();

        var document = await world.DocumentAsync();

        Assert.Empty(document.RootElement.GetProperty("receipts").EnumerateArray());
        Assert.Empty(document.RootElement.GetProperty("budgets").EnumerateArray());
        Assert.Empty(document.RootElement.GetProperty("warranties").EnumerateArray());
        Assert.Empty(document.RootElement.GetProperty("categories").EnumerateArray());
    }

    [Fact]
    public async Task The_file_name_carries_the_clocks_date_and_the_zip_extension()
    {
        var world = new World();

        var result = await world.ExportAsync();

        Assert.Equal("kvitton-mina-uppgifter-2026-09-01.zip", result.Value.FileName);
    }

    [Fact]
    public async Task A_token_that_outlived_its_account_is_refused()
    {
        var world = new World();
        world.Identity = StubAccountLookup.Empty();

        var result = await world.ExportAsync();

        Assert.True(result.IsFailure);
        Assert.Equal("auth.invalid_credentials", result.Error.Code);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new ExportMyData(Guid.Empty));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static List<ZipArchiveEntry> ImageEntries(ZipArchive zip) =>
        [.. zip.Entries.Where(entry => entry.FullName.StartsWith("bilder/", StringComparison.Ordinal))];

    private static JsonDocument ReadDocument(ZipArchive zip)
    {
        using var stream = zip.GetEntry("data.json")!.Open();

        return JsonDocument.Parse(new StreamReader(stream, Encoding.UTF8).ReadToEnd());
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);

        return buffer.ToArray();
    }

    private sealed class World
    {
        public World()
        {
            Rebuild();
        }

        private ServiceProvider _provider = null!;

        public FakeExportReadModel ReadModel { get; } = new();

        public FakeImageStore Images { get; } = new();

        public FakeCategoryRepository Categories { get; } = new();

        public Kvitton.Application.Tests.Budgets.FakeBudgetRepository Budgets { get; } = new();

        public Kvitton.Application.Tests.Warranties.FakeWarrantyRepository Warranties { get; } = new();

        public FakeUserProfileStore Profiles { get; } = new();

        public IIdentityService Identity
        {
            get => _identity;
            set
            {
                _identity = value;
                Rebuild();
            }
        }

        private IIdentityService _identity =
            StubAccountLookup.Returning(Owner, "owner@example.com", emailVerified: true);

        public IReadOnlyList<ReceiptExportRow> Rows
        {
            get => ReadModel.Rows;
            set => ReadModel.Rows = value;
        }

        private void Rebuild()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IIdentityService>(_identity);
            services.AddSingleton<IUserProfileStore>(Profiles);
            services.AddSingleton<IReceiptExportReadModel>(ReadModel);
            services.AddSingleton<IReceiptImageStore>(Images);
            services.AddSingleton<Kvitton.Application.Categories.ICategoryRepository>(Categories);
            services.AddSingleton<Kvitton.Application.Budgets.IBudgetRepository>(Budgets);
            services.AddSingleton<Kvitton.Application.Warranties.IWarrantyRepository>(Warranties);
            services.AddSingleton<IClock>(new Clock());

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public async Task<ZipArchive> OpenAsync()
        {
            var result = await ExportAsync();

            return new ZipArchive(new MemoryStream(result.Value.Bytes), ZipArchiveMode.Read);
        }

        public async Task<JsonDocument> DocumentAsync()
        {
            using var zip = await OpenAsync();

            return ReadDocument(zip);
        }

        public Task<Result<MyDataArchive>> ExportAsync() => SendAsync(new ExportMyData(Owner));

        public Task<Result<MyDataArchive>> SendAsync(
            ExportMyData request,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(request, cancellationToken);
    }

    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow => Now;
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
