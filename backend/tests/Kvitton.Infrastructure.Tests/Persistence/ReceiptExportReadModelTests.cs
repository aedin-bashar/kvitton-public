using Kvitton.Application.Export;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class ReceiptExportReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public ReceiptExportReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Only_the_callers_receipts_are_exported()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 10), "Willys")
            .ConfigureAwait(true);
        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 10), "ICA")
            .ConfigureAwait(true);

        var row = Assert.Single(await ReadAsync(owner).ConfigureAwait(true));

        Assert.Equal("Willys", row.MerchantName);
    }

    [RequiresSqlServerFact]
    public async Task A_status_filter_narrows_the_statement_to_that_status()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 5), "A")
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 8, 6), "B")
            .ConfigureAwait(true);

        var row = Assert.Single(
            await ReadAsync(owner, ReceiptStatus.Confirmed).ConfigureAwait(true));

        Assert.Equal("A", row.MerchantName);
    }

    [RequiresSqlServerFact]
    public async Task The_category_filters_narrow_to_one_category_or_to_the_uncategorised()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(
            owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 5), "Filed", Category.FallbackId)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 6), "Unfiled")
            .ConfigureAwait(true);

        var filed = Assert.Single(
            await ReadAsync(owner, category: ReceiptCategoryFilter.For(Category.FallbackId))
                .ConfigureAwait(true));
        Assert.Equal("Filed", filed.MerchantName);
        Assert.Equal(Category.FallbackId, filed.CategoryId);

        var unfiled = Assert.Single(
            await ReadAsync(owner, category: ReceiptCategoryFilter.Uncategorised).ConfigureAwait(true));
        Assert.Equal("Unfiled", unfiled.MerchantName);
        Assert.Null(unfiled.CategoryId);
    }

    [RequiresSqlServerFact]
    public async Task Each_receipt_carries_its_lines_nested_and_in_printed_order()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(
            owner,
            ReceiptStatus.Confirmed,
            new DateOnly(2026, 8, 10),
            "Willys",
            items: [("Mjölk", 1m, 16.50m), ("Bröd", 2m, 24.00m)]).ConfigureAwait(true);

        var row = Assert.Single(await ReadAsync(owner).ConfigureAwait(true));

        Assert.Equal(["Mjölk", "Bröd"], row.Items.Select(item => item.Description));
        Assert.Equal([0, 1], row.Items.Select(item => item.SortOrder));
        Assert.Equal(16.50m, row.Items[0].TotalPrice);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_lines_comes_back_with_an_empty_item_list()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 10), "Circle K")
            .ConfigureAwait(true);

        Assert.Empty(Assert.Single(await ReadAsync(owner).ConfigureAwait(true)).Items);
    }

    [RequiresSqlServerFact]
    public async Task The_rows_come_back_purchase_date_then_id()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 12), "Later")
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 1), "Earlier")
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner).ConfigureAwait(true);

        Assert.Equal(["Earlier", "Later"], rows.Select(row => row.MerchantName));
    }

    [RequiresSqlServerFact]
    public async Task The_shop_the_amounts_and_the_currency_round_trip()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 9), "Hemköp")
            .ConfigureAwait(true);

        var row = Assert.Single(await ReadAsync(owner).ConfigureAwait(true));

        Assert.Equal("Hemköp", row.MerchantName);
        Assert.Equal(new DateOnly(2026, 8, 9), row.TransactionDate);
        Assert.Equal(72.32m, row.Subtotal);
        Assert.Equal(8.68m, row.Tax);
        Assert.Equal(81.00m, row.Total);
        Assert.Equal("SEK", row.CurrencyCode);
    }

    [RequiresSqlServerFact]
    public async Task The_read_takes_no_blob_column_but_does_read_the_line_items()
    {
        await using var context = _database.CreateContext();

        var sql = SqlReceiptExportReadModel
            .Exported(context, Guid.NewGuid(), status: null, ReceiptCategoryFilter.Any)
            .ToQueryString();

        Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("Thumbnail", sql, StringComparison.Ordinal);
        Assert.Contains("ReceiptItems", sql, StringComparison.Ordinal);
    }

    private async Task<IReadOnlyList<ReceiptExportRow>> ReadAsync(
        Guid userId,
        ReceiptStatus? status = null,
        ReceiptCategoryFilter category = default)
    {
        await using var context = _database.CreateContext();

        return await new SqlReceiptExportReadModel(context)
            .ReadForExportAsync(userId, status, category)
            .ConfigureAwait(true);
    }

    private async Task<ReceiptId> SeedReceiptAsync(
        Guid userId,
        ReceiptStatus status,
        DateOnly? date,
        string merchant,
        CategoryId? categoryId = null,
        IReadOnlyList<(string Description, decimal? Quantity, decimal? TotalPrice)>? items = null)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From(merchant),
                    0.97m,
                    merchant),
                TransactionDate = date is { } day
                    ? ExtractedField<DateOnly>.Extracted(day, 0.98m)
                    : null,
                Subtotal = ExtractedField<Money>.Extracted(Money.From(72.32m, "SEK"), 0.98m),
                TotalTax = ExtractedField<Money>.Extracted(Money.From(8.68m, "SEK"), 0.98m),
                Total = ExtractedField<Money>.Extracted(Money.From(81.00m, "SEK"), 0.98m),
                Items =
                [
                    .. (items ?? []).Select(item => new ReceiptItemReading(
                        ReceiptItemValues.From(item.Description, item.Quantity, null, item.TotalPrice),
                        0.9m)),
                ],
            },
            Noon.AddSeconds(3));

        if (categoryId is { } id)
        {
            receipt.Categorize([], [], id, Noon.AddSeconds(4));
        }

        receipt.CompleteExtraction(Noon.AddSeconds(5));

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(Noon.AddSeconds(6));
        }

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"receipt-export-{id:N}@kvitton.test";

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(address)
        {
            Id = id,
            Email = address,
            NormalizedUserName = address.ToUpperInvariant(),
            NormalizedEmail = address.ToUpperInvariant(),
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }
}
