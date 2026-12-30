using ClosedXML.Excel;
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

public class ExportReceiptsXlsxTests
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
    public async Task The_workbook_has_a_receipts_sheet_and_a_line_items_sheet_with_their_header_rows()
    {
        var world = new World();

        using var workbook = await world.ExportAsync(Request());

        var receipts = workbook.Worksheet("Kvitton");
        var lines = workbook.Worksheet("Rader");

        Assert.Equal(
            "Kvitto-ID|Inköpsdatum|Butik|Kategori|Valuta|Delsumma|Moms|Dricks|Totalt|Företagsutlägg",
            HeaderRow(receipts));
        Assert.Equal(
            "Kvitto-ID|Radnr|Artikel|Antal|Styckpris|Radsumma|Moms%",
            HeaderRow(lines));
    }

    [Fact]
    public async Task A_receipt_with_lines_is_one_row_on_each_sheet_per_line_linked_by_the_receipt_id()
    {
        var world = new World();

        var receipt = Receipt(merchant: "Willys", items: [Item("Mjölk"), Item("Bröd")]);
        world.Rows = [receipt];

        using var workbook = await world.ExportAsync(Request());

        var receipts = workbook.Worksheet("Kvitton");
        var lines = workbook.Worksheet("Rader");

        Assert.Equal(2, receipts.RowsUsed().Count());
        Assert.Equal(3, lines.RowsUsed().Count());

        var receiptId = receipt.ReceiptId.Value.ToString();

        Assert.Equal(receiptId, lines.Cell(2, 1).GetString());
        Assert.Equal("Mjölk", lines.Cell(2, 3).GetString());
        Assert.Equal(receiptId, lines.Cell(3, 1).GetString());
        Assert.Equal("Bröd", lines.Cell(3, 3).GetString());
    }

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+1")]
    [InlineData("-1")]
    [InlineData("@SUM(A1)")]
    public async Task Text_that_looks_like_a_formula_is_stored_as_text(string text)
    {
        var world = new World();

        world.Rows = [Receipt(merchant: text, items: [Item(text)])];

        using var workbook = await world.ExportAsync(Request());

        foreach (var cell in new[] { workbook.Worksheet("Kvitton").Cell(2, 3), workbook.Worksheet("Rader").Cell(2, 3) })
        {
            Assert.False(cell.HasFormula);
            Assert.Equal(XLDataType.Text, cell.DataType);
            Assert.Equal(text, cell.GetString());
        }
    }

    [Fact]
    public async Task A_receipt_with_no_lines_is_a_row_on_the_receipts_sheet_and_nothing_on_the_line_sheet()
    {
        var world = new World();

        world.Rows = [Receipt(merchant: "Circle K")];

        using var workbook = await world.ExportAsync(Request());

        Assert.Equal(2, workbook.Worksheet("Kvitton").RowsUsed().Count());
        Assert.Single(workbook.Worksheet("Rader").RowsUsed());
    }

    [Fact]
    public async Task The_category_id_is_resolved_to_its_swedish_name()
    {
        var world = new World();

        world.Categories.Categories.Add(Category.CreateSystem(
            Groceries, "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));
        world.Rows = [Receipt(categoryId: Groceries)];

        using var workbook = await world.ExportAsync(Request());

        Assert.Equal("Livsmedel", workbook.Worksheet("Kvitton").Cell(2, 4).GetString());
    }

    [Fact]
    public async Task A_receipt_filed_under_no_category_has_an_empty_kategori_cell()
    {
        var world = new World();

        world.Rows = [Receipt(categoryId: null)];

        Assert.Equal(
            string.Empty,
            (await world.ExportAsync(Request())).Worksheet("Kvitton").Cell(2, 4).GetString());
    }

    [Fact]
    public async Task The_business_flag_is_written_as_ja_or_nej()
    {
        var world = new World();

        world.Rows =
        [
            Receipt(merchant: "A", business: true),
            Receipt(merchant: "B", business: false),
        ];

        using var workbook = await world.ExportAsync(Request());
        var receipts = workbook.Worksheet("Kvitton");

        Assert.Equal("Ja", receipts.Cell(2, 10).GetString());
        Assert.Equal("Nej", receipts.Cell(3, 10).GetString());
    }

    [Fact]
    public async Task Dates_and_amounts_are_native_cells_not_text()
    {
        var world = new World();

        world.Rows = [Receipt()];

        using var workbook = await world.ExportAsync(Request());
        var receipts = workbook.Worksheet("Kvitton");

        Assert.Equal(new DateTime(2026, 8, 12), receipts.Cell(2, 2).GetDateTime());
        Assert.Equal("SEK", receipts.Cell(2, 5).GetString());
        Assert.Equal(72.32m, receipts.Cell(2, 6).GetValue<decimal>());
        Assert.True(receipts.Cell(2, 6).DataType == XLDataType.Number);
    }

    [Fact]
    public async Task The_status_and_category_filter_reach_the_read_model_untouched()
    {
        var world = new World();

        var filter = ReceiptCategoryFilter.For(Groceries);

        using var workbook = await world.ExportAsync(
            new ExportReceiptsXlsx(Owner, ReceiptStatus.NeedsReview, filter));

        Assert.Equal((Owner, ReceiptStatus.NeedsReview, filter), world.ReadModel.LastRead);
    }

    [Fact]
    public async Task A_caller_with_no_matching_receipts_gets_a_header_only_workbook()
    {
        var world = new World();

        using var workbook = await world.ExportAsync(Request());

        Assert.Single(workbook.Worksheet("Kvitton").RowsUsed());
        Assert.Single(workbook.Worksheet("Rader").RowsUsed());
    }

    [Fact]
    public async Task The_file_name_carries_the_clocks_date_and_the_xlsx_extension()
    {
        var world = new World();

        var result = await world.ExportRawAsync(Request());

        Assert.Equal("kvitton-export-2026-08-31.xlsx", result.Value.FileName);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.ExportRawAsync(
            new ExportReceiptsXlsx(Guid.Empty, null, ReceiptCategoryFilter.Any));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static ExportReceiptsXlsx Request() =>
        new(Owner, null, ReceiptCategoryFilter.Any);

    private static string HeaderRow(IXLWorksheet sheet) =>
        string.Join('|', sheet.Row(1).CellsUsed().Select(cell => cell.GetString()));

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

        public async Task<XLWorkbook> ExportAsync(
            ExportReceiptsXlsx request,
            CancellationToken cancellationToken = default)
        {
            var result = await ExportRawAsync(request, cancellationToken);

            return new XLWorkbook(new MemoryStream(result.Value.Bytes));
        }

        public Task<Result<ReceiptXlsxExport>> ExportRawAsync(
            ExportReceiptsXlsx request,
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
