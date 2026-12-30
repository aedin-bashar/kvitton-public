using Kvitton.Application.Search;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class SearchReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public SearchReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_merchant_whose_name_contains_the_term_comes_back_with_the_receipt_it_was_on()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var ica = await SeedMerchantAsync("ICA Maxi Lindhagen", "Stockholm").ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 742.50m, ica,
            [("Bröd", 1m, 25m, 25m)]).ConfigureAwait(true);

        var rows = await Merchants(owner, "maxi").ConfigureAwait(true);

        var row = Assert.Single(rows);
        Assert.Equal(ica.Id, row.MerchantId);
        Assert.StartsWith("ICA Maxi Lindhagen", row.Name, StringComparison.Ordinal);
        Assert.Equal("Stockholm", row.City);
        Assert.Equal(new DateOnly(2026, 7, 9), row.Date);
        Assert.Equal(742.50m, row.Total);
        Assert.Equal("SEK", row.CurrencyCode);
    }

    [RequiresSqlServerFact]
    public async Task A_percent_sign_in_the_term_is_matched_literally()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("ICA Maxi Lindhagen", "Stockholm").ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 50m, shop, [])
            .ConfigureAwait(true);

        Assert.Empty(await Merchants(owner, "%").ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task Only_confirmed_and_needs_review_receipts_are_searched()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("Clas Ohlson", "Insjön").ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 6, 1), 89m, shop,
            [("Batterier AA 4-pack", 1m, 89m, 89m)]).ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Processing, new DateOnly(2026, 6, 2), 89m, shop,
            [("Batterier AA 4-pack", 1m, 89m, 89m)]).ConfigureAwait(true);

        Assert.Single(await Items(owner, "batterier").ConfigureAwait(true));
        Assert.Single(await Merchants(owner, "clas").ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task The_money_window_is_half_open()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("ICA", "Stockholm").ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 1), 742.00m, shop, [])
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 2), 742.99m, shop, [])
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 3), 743.00m, shop, [])
            .ConfigureAwait(true);

        var rows = await ReceiptsByTotal(owner, 742m, 743m).ConfigureAwait(true);

        Assert.Equal([742.99m, 742.00m], rows.Select(row => row.Total));
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_total_matches_no_money_window()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("ICA", "Stockholm").ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 7, 1), null, shop, [])
            .ConfigureAwait(true);

        Assert.Empty(await ReceiptsByTotal(owner, 0m, 1_000_000m).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_search_is_scoped_to_the_caller()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("Willys Hornsberg", "Stockholm").ConfigureAwait(true);

        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 120m, shop,
            [("Willys frukostgröt", 1m, 20m, 20m)]).ConfigureAwait(true);

        Assert.Empty(await Merchants(owner, "willys").ConfigureAwait(true));
        Assert.Empty(await Items(owner, "gröt").ConfigureAwait(true));
        Assert.Empty(await ReceiptsByTotal(owner, 120m, 121m).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task No_search_read_takes_a_blob_column_or_reaches_the_image_table()
    {
        await using var context = _database.CreateContext();

        var user = Guid.NewGuid();
        var bodies = new[]
        {
            SqlSearchReadModel.Merchants(context, user, "ica").ToQueryString(),
            SqlSearchReadModel.Items(context, user, "mjölk", 26).ToQueryString(),
            SqlSearchReadModel.ReceiptsByTotal(context, user, 700m, 701m, 26).ToQueryString(),
        };

        foreach (var sql in bodies)
        {
            Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("Thumbnail", sql, StringComparison.Ordinal);
        }
    }

    private async Task<IReadOnlyList<MerchantSearchRow>> Merchants(Guid userId, string term)
    {
        await using var context = _database.CreateContext();

        return await new SqlSearchReadModel(context)
            .SearchMerchantsAsync(userId, term)
            .ConfigureAwait(true);
    }

    private async Task<IReadOnlyList<ItemSearchRow>> Items(Guid userId, string term)
    {
        await using var context = _database.CreateContext();

        return await new SqlSearchReadModel(context)
            .SearchItemsAsync(userId, term, 26)
            .ConfigureAwait(true);
    }

    private async Task<IReadOnlyList<ReceiptSearchRow>> ReceiptsByTotal(Guid userId, decimal min, decimal max)
    {
        await using var context = _database.CreateContext();

        return await new SqlSearchReadModel(context)
            .SearchReceiptsByTotalAsync(userId, min, max, 26)
            .ConfigureAwait(true);
    }

    private async Task<Merchant> SeedMerchantAsync(string name, string city)
    {
        var merchant = Merchant.FirstSeen(MerchantName.From($"{name} {Guid.NewGuid():N}"), Noon);
        merchant.DescribeAddress(address: null, postalCode: null, city, CountryCode.From("SE"));

        await using var context = _database.CreateContext();

        context.Merchants.Add(merchant);
        await context.SaveChangesAsync().ConfigureAwait(true);

        return merchant;
    }

    private async Task SeedReceiptAsync(
        Guid userId,
        ReceiptStatus status,
        DateOnly? date,
        decimal? total,
        Merchant shop,
        IReadOnlyList<(string Description, decimal? Quantity, decimal? UnitPrice, decimal? TotalPrice)> items)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From(shop.CanonicalName),
                    0.97m,
                    shop.CanonicalName),
                TransactionDate = date is { } day
                    ? ExtractedField<DateOnly>.Extracted(day, 0.98m)
                    : null,
                Total = total is { } amount
                    ? ExtractedField<Money>.Extracted(Money.From(amount, "SEK"), 0.98m)
                    : null,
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

        receipt.FileUnder(
            await context.Merchants.SingleAsync(m => m.Id == shop.Id).ConfigureAwait(true),
            Noon.AddSeconds(4));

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
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser($"search-{id:N}@kvitton.test")
        {
            Id = id,
            UserName = $"search-{id:N}@kvitton.test",
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }
}
