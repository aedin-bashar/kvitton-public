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

public class ExportReceiptsCsvTests
{
    private static readonly Guid Owner = Guid.Parse("c1c1c1c1-0000-4000-8000-000000000001");

    private static readonly DateTimeOffset Now = new(2026, 8, 31, 9, 41, 0, TimeSpan.Zero);

    private static readonly CategoryId Groceries =
        new(Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001"));

    private static ReceiptExportRow Receipt(
        string? merchant = "ICA",
        CategoryId? categoryId = null,
        bool business = false,
        IReadOnlyList<ReceiptExportItemRow>? items = null) =>
        new(
            ReceiptId.New(),
            new DateOnly(2026, 8, 12),
            merchant,
            categoryId,
            ReceiptStatus.Confirmed,
            "SEK",
            72.32m,
            8.68m,
            null,
            81.00m,
            business,
            items ?? []);

    private static ReceiptExportItemRow Item(string description, decimal? total = 25.50m) =>
        new(0, description, 1m, total, total, 12.00m, "7310865004703");

    [Fact]
    public async Task The_file_opens_with_a_header_row()
    {
        var world = new World();

        var csv = (await world.ExportAsync(Request())).Value.Csv;

        var header = Lines(csv)[0];

        Assert.StartsWith("Kvitto-ID,Inköpsdatum,Butik,Kategori,Valuta,", header);
        Assert.EndsWith(",Radnr,Artikel,Antal,Styckpris,Radsumma,Moms%", header);
    }

    [Fact]
    public async Task A_receipt_with_lines_becomes_one_row_per_line_with_its_own_columns_repeated()
    {
        var world = new World();

        world.Rows = [Receipt(merchant: "Willys", items: [Item("Mjölk"), Item("Bröd")])];

        var lines = Lines((await world.ExportAsync(Request())).Value.Csv);

        Assert.Equal(3, lines.Length);
        Assert.Contains("Willys", lines[1]);
        Assert.Contains("Mjölk", lines[1]);
        Assert.Contains("Willys", lines[2]);
        Assert.Contains("Bröd", lines[2]);
    }

    [Fact]
    public async Task A_receipt_with_no_lines_is_a_single_row_with_the_line_columns_empty()
    {
        var world = new World();

        world.Rows = [Receipt(merchant: "Circle K")];

        var lines = Lines((await world.ExportAsync(Request())).Value.Csv);

        Assert.Equal(2, lines.Length);
        Assert.Contains("Circle K", lines[1]);

        Assert.EndsWith(",Nej,,,,,,", lines[1]);
    }

    [Fact]
    public async Task A_field_with_a_comma_or_a_quote_is_wrapped_and_its_quotes_doubled()
    {
        var world = new World();

        world.Rows = [Receipt(merchant: "ICA Nära, \"Torget\"", items: [Item("Kaffe")])];

        var row = Lines((await world.ExportAsync(Request())).Value.Csv)[1];

        Assert.Contains("\"ICA Nära, \"\"Torget\"\"\"", row);
    }

    [Fact]
    public async Task A_line_break_inside_a_field_is_quoted_rather_than_ending_the_row()
    {
        var world = new World();

        world.Rows = [Receipt(merchant: "Two\nLines", items: [Item("X")])];

        var csv = (await world.ExportAsync(Request())).Value.Csv;

        Assert.Equal(2, Lines(csv).Length);
        Assert.Contains("\"Two\nLines\"", csv);
    }

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+46 70", "'+46 70")]
    [InlineData("-20% rabatt", "'-20% rabatt")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("  =1+1", "  '=1+1")]
    [InlineData("\t=1+1", "\t'=1+1")]
    [InlineData("\uFF1D1+1", "'\uFF1D1+1")]
    [InlineData("Kaffe;=1+1", "Kaffe;'=1+1")]
    [InlineData("Kaffe;\"=1+1\"", "\"Kaffe;\"\"'=1+1\"\"\"")]
    [InlineData("Kaffe\n=1+1", "\"Kaffe\n'=1+1\"")]
    [InlineData("=HYPERLINK(\"x\",\"y\")", "\"'=HYPERLINK(\"\"x\"\",\"\"y\"\")\"")]
    [InlineData("Coca-Cola 1+1 a=b x@y", "Coca-Cola 1+1 a=b x@y")]
    public async Task Text_cannot_start_a_formula_in_a_spreadsheet(string text, string expected)
    {
        var world = new World();

        world.Rows = [Receipt(merchant: text, items: [Item(text)])];

        var csv = (await world.ExportAsync(Request())).Value.Csv;

        Assert.Contains($"2026-08-12,{expected},", csv);
        Assert.Contains($",Nej,0,{expected},1,", csv);
    }

    [Fact]
    public async Task A_category_name_cannot_start_a_formula_either()
    {
        var world = new World();

        world.Categories.Categories.Add(Category.CreateSystem(
            Groceries, "livsmedel", "=1+1", "Groceries", "cart", "#0d9488", 1));
        world.Rows = [Receipt(categoryId: Groceries, items: [Item("Ost")])];

        Assert.Contains(",'=1+1,SEK,", (await world.ExportAsync(Request())).Value.Csv);
    }

    [Fact]
    public async Task A_negative_amount_is_still_a_number()
    {
        var world = new World();

        world.Rows = [Receipt(items: [Item("Rabatt", total: -5.00m)])];

        var csv = (await world.ExportAsync(Request())).Value.Csv;

        Assert.Contains(",Rabatt,1,-5.00,-5.00,12.00", csv);
        Assert.DoesNotContain("'", csv);
    }

    [Fact]
    public async Task The_category_id_is_resolved_to_its_swedish_name()
    {
        var world = new World();

        world.Categories.Categories.Add(Category.CreateSystem(
            Groceries, "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));
        world.Rows = [Receipt(categoryId: Groceries, items: [Item("Ost")])];

        var row = Lines((await world.ExportAsync(Request())).Value.Csv)[1];

        Assert.Contains(",Livsmedel,", row);
    }

    [Fact]
    public async Task A_receipt_filed_under_no_category_has_an_empty_kategori_cell()
    {
        var world = new World();

        world.Rows = [Receipt(categoryId: null, items: [Item("Ost")])];

        Assert.Contains("ICA,,SEK,", Lines((await world.ExportAsync(Request())).Value.Csv)[1]);
    }

    [Fact]
    public async Task The_business_flag_is_written_as_ja_or_nej()
    {
        var world = new World();

        world.Rows =
        [
            Receipt(merchant: "A", business: true, items: [Item("x")]),
            Receipt(merchant: "B", business: false, items: [Item("y")]),
        ];

        var lines = Lines((await world.ExportAsync(Request())).Value.Csv);

        Assert.Contains(",Ja,", lines[1]);
        Assert.Contains(",Nej,", lines[2]);
    }

    [Fact]
    public async Task Numbers_and_dates_are_written_in_the_invariant_culture()
    {
        var world = new World();

        world.Rows = [Receipt(items: [Item("x", total: 1234.50m)])];

        var row = Lines((await world.ExportAsync(Request())).Value.Csv)[1];

        Assert.Contains("2026-08-12", row);
        Assert.Contains("1234.50", row);
        Assert.DoesNotContain("1 234,50", row);
    }

    [Fact]
    public async Task The_status_and_category_filter_reach_the_read_model_untouched()
    {
        var world = new World();

        var filter = ReceiptCategoryFilter.For(Groceries);

        await world.ExportAsync(new ExportReceiptsCsv(Owner, ReceiptStatus.NeedsReview, filter));

        Assert.Equal((Owner, ReceiptStatus.NeedsReview, filter), world.ReadModel.LastRead);
    }

    [Fact]
    public async Task A_caller_with_no_matching_receipts_gets_a_header_only_file()
    {
        var world = new World();

        var result = await world.ExportAsync(Request());

        Assert.True(result.IsSuccess);
        Assert.Single(Lines(result.Value.Csv));
    }

    [Fact]
    public async Task The_file_name_carries_the_clocks_date()
    {
        var world = new World();

        Assert.Equal("kvitton-export-2026-08-31.csv", (await world.ExportAsync(Request())).Value.FileName);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.ExportAsync(
            new ExportReceiptsCsv(Guid.Empty, null, ReceiptCategoryFilter.Any));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static ExportReceiptsCsv Request() =>
        new(Owner, null, ReceiptCategoryFilter.Any);

    private static string[] Lines(string csv) =>
        csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IReceiptExportReadModel>(ReadModel);
            services.AddSingleton<Kvitton.Application.Categories.ICategoryRepository>(Categories);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeExportReadModel ReadModel { get; } = new();

        public FakeCategoryRepository Categories { get; } = new();

        public IReadOnlyList<ReceiptExportRow> Rows
        {
            get => ReadModel.Rows;
            set => ReadModel.Rows = value;
        }

        public Task<Result<ReceiptCsvExport>> ExportAsync(
            ExportReceiptsCsv request,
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
}
