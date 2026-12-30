using Kvitton.Application.Insights;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class ItemInsightsReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public ItemInsightsReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Every_line_comes_back_with_the_grouping_key_the_aggregate_wrote()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(
            owner,
            ReceiptStatus.Confirmed,
            new DateOnly(2026, 7, 9),
            [("ARLA MELLANMJÖLK 1,5L", 2m, 18.50m, 37.00m)]).ConfigureAwait(true);

        var line = Assert.Single(
            await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
                .ConfigureAwait(true));

        Assert.Equal("arla mellanmjölk", line.NormalisedName);
        Assert.Equal("ARLA MELLANMJÖLK 1,5L", line.Description);
        Assert.Equal(new DateOnly(2026, 7, 9), line.Date);
        Assert.Equal(2m, line.Quantity);
        Assert.Equal(18.50m, line.UnitPrice);
        Assert.Equal(37.00m, line.TotalPrice);
        Assert.Equal("SEK", line.CurrencyCode);
    }

    [RequiresSqlServerFact]
    public async Task A_line_on_a_receipt_outside_the_range_is_in_no_period()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9),
            [("MJÖLK", 1m, 18.50m, 18.50m)]).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 6, 30),
            [("KAFFE", 1m, 79.00m, 79.00m)]).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 1),
            [("ÄGG", 1m, 44.00m, 44.00m)]).ConfigureAwait(true);

        var lines = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Equal("mjölk", Assert.Single(lines).NormalisedName);
    }

    [RequiresSqlServerFact]
    public async Task Automatically_saved_line_items_are_available_without_confirmation()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 7, 9),
            [("MJÖLK", 1m, 18.50m, 18.50m)]).ConfigureAwait(true);

        var lines = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Equal(18.50m, Assert.Single(lines).TotalPrice);
    }

    [RequiresSqlServerFact]
    public async Task Somebody_else_s_lines_are_in_no_period_of_mine()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9),
            [("MJÖLK", 1m, 18.50m, 18.50m)]).ConfigureAwait(true);

        var lines = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Empty(lines);
    }

    [RequiresSqlServerFact]
    public async Task A_line_on_a_receipt_with_no_transaction_date_is_in_no_period()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, date: null,
            [("MJÖLK", 1m, 18.50m, 18.50m)]).ConfigureAwait(true);

        var lines = await ReadAsync(owner, DateOnly.MinValue, DateOnly.MaxValue)
            .ConfigureAwait(true);

        Assert.Empty(lines);
    }

    [RequiresSqlServerFact]
    public async Task The_history_matches_the_key_across_two_spellings_and_across_shops()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var ica = await SeedMerchantAsync().ConfigureAwait(true);
        var willys = await SeedMerchantAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 1, 12),
            [("ARLA MELLANMJÖLK 1,5L", 1m, 16.60m, 16.60m)], ica).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 20),
            [("Arla Mellanmj 1.5 l", 1m, 18.90m, 18.90m)], willys).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 21),
            [("KAFFE ZOÉGAS 450G", 1m, 79.00m, 79.00m)], ica).ConfigureAwait(true);

        var history = await HistoryAsync(owner, "arla mellanmjölk").ConfigureAwait(true);

        Assert.Equal(2, history.Count);
        Assert.Equal(
            [16.60m, 18.90m],
            history.OrderBy(purchase => purchase.Date).Select(purchase => purchase.UnitPrice));
        Assert.Equal(
            [ica.Id, willys.Id],
            history.OrderBy(purchase => purchase.Date).Select(purchase => purchase.MerchantId!.Value));
    }

    [RequiresSqlServerFact]
    public async Task The_history_at_one_shop_holds_only_that_shop_s_purchases()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var ica = await SeedMerchantAsync().ConfigureAwait(true);
        var willys = await SeedMerchantAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 1, 12),
            [("MJÖLK", 1m, 16.60m, 16.60m)], ica).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 20),
            [("MJÖLK", 1m, 18.90m, 18.90m)], willys).ConfigureAwait(true);

        var history = await HistoryAsync(owner, "mjölk", ica.Id).ConfigureAwait(true);

        Assert.Equal(ica.Id, Assert.Single(history).MerchantId);

        await using var context = _database.CreateContext();

        Assert.Contains(
            "MerchantId",
            SqlItemInsightsReadModel.PurchasesOf(context, owner, "mjölk", ica.Id).ToQueryString(),
            StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task The_history_is_bounded_by_no_period()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2021, 3, 4),
            [("MJÖLK", 1m, 12.90m, 12.90m)], shop).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 20),
            [("MJÖLK", 1m, 18.90m, 18.90m)], shop).ConfigureAwait(true);

        Assert.Equal(2, (await HistoryAsync(owner, "mjölk").ConfigureAwait(true)).Count);
    }

    [RequiresSqlServerFact]
    public async Task Somebody_else_s_purchases_are_in_no_history_of_mine()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync().ConfigureAwait(true);

        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 20),
            [("MJÖLK", 1m, 18.90m, 18.90m)], shop).ConfigureAwait(true);

        Assert.Empty(await HistoryAsync(owner, "mjölk").ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task Both_item_reads_take_no_blob_column()
    {
        await using var context = _database.CreateContext();

        var lines = SqlItemInsightsReadModel
            .CountedLines(context, Guid.NewGuid(), new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ToQueryString();
        var purchases = SqlItemInsightsReadModel
            .PurchasesOf(context, Guid.NewGuid(), "mjölk", merchantId: null)
            .ToQueryString();

        foreach (var sql in new[] { lines, purchases })
        {
            Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("Thumbnail", sql, StringComparison.Ordinal);
            Assert.Contains("ReceiptItems", sql, StringComparison.Ordinal);
        }
    }

    [RequiresSqlServerFact]
    public async Task Price_history_can_be_scoped_to_one_month_before_reading_items()
    {
        var owner = await SeedUserAsync();
        var stranger = await SeedUserAsync();
        var shop = await SeedMerchantAsync();
        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 7, 1), [("Milk", 1m, 10m, 10m)], shop);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 31), [("Milk", 1m, 20m, 20m)], shop);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 1), [("Milk", 1m, 30m, 30m)], shop);
        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 15), [("Milk", 1m, 999m, 999m)], shop);
        await using var context = _database.CreateContext();
        var rows = await new SqlItemInsightsReadModel(context).ReadPriceHistoryAsync(owner, "milk", shop.Id,
            from: new DateOnly(2026, 7, 1), to: new DateOnly(2026, 7, 31));
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal(7, row.Date.Month));
        Assert.Equal(3, (await HistoryAsync(owner, "milk", shop.Id)).Count);
    }

    private async Task<IReadOnlyList<ItemLineRow>> ReadAsync(Guid userId, DateOnly from, DateOnly to)
    {
        await using var context = _database.CreateContext();

        return await new SqlItemInsightsReadModel(context)
            .ReadAsync(userId, from, to)
            .ConfigureAwait(true);
    }

    private async Task<IReadOnlyList<ItemPriceRow>> HistoryAsync(
        Guid userId,
        string normalisedName,
        MerchantId? merchantId = null)
    {
        await using var context = _database.CreateContext();

        return await new SqlItemInsightsReadModel(context)
            .ReadPriceHistoryAsync(userId, normalisedName, merchantId)
            .ConfigureAwait(true);
    }

    private async Task<Merchant> SeedMerchantAsync()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From($"Butik {Guid.NewGuid():N}"), Noon);

        await using var context = _database.CreateContext();

        context.Merchants.Add(merchant);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return merchant;
    }

    private async Task<ReceiptId> SeedReceiptAsync(
        Guid userId,
        ReceiptStatus status,
        DateOnly? date,
        IReadOnlyList<(string Description, decimal? Quantity, decimal? UnitPrice, decimal? TotalPrice)> items,
        Merchant? shop = null)
    {
        var merchantName = shop?.CanonicalName ?? "ICA Maxi Lindhagen";
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From(merchantName),
                    0.97m,
                    merchantName),
                TransactionDate = date is { } day
                    ? ExtractedField<DateOnly>.Extracted(day, 0.98m)
                    : null,
                Total = ExtractedField<Money>.Extracted(Money.From(100m, "SEK"), 0.98m),
                Items =
                [
                    .. items.Select(item => new ReceiptItemReading(
                        ReceiptItemValues.From(
                            item.Description,
                            item.Quantity,
                            item.UnitPrice,
                            item.TotalPrice),
                        0.9m)),
                ],
            },
            Noon.AddSeconds(3));

        await using var context = _database.CreateContext();

        if (shop is not null)
        {
            receipt.FileUnder(
                await context.Merchants.SingleAsync(m => m.Id == shop.Id).ConfigureAwait(true),
                Noon.AddSeconds(4));
        }

        if (status is not ReceiptStatus.Processing)
        {
            receipt.CompleteExtraction(Noon.AddSeconds(5));
        }

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(Noon.AddSeconds(6));
        }

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"item-insights-{id:N}@kvitton.test";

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
