using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class MerchantInsightsReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public MerchantInsightsReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task It_sums_saved_and_reviewed_receipts_but_not_processing_or_other_owners()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("ICA Maxi Lindhagen", "Lindhagensgatan 76", "Stockholm")
            .ConfigureAwait(true);

        await SeedReceiptAsync(owner, "ICA Maxi Lindhagen", ReceiptStatus.Confirmed,
            new DateOnly(2026, 1, 8), 200.00m, [("Mjölk", 15.00m)]).ConfigureAwait(true);
        await SeedReceiptAsync(owner, "ICA Maxi Lindhagen", ReceiptStatus.Confirmed,
            new DateOnly(2026, 7, 27), 300.00m, [("Mjölk", 16.00m)]).ConfigureAwait(true);

        await SeedReceiptAsync(owner, "ICA Maxi Lindhagen", ReceiptStatus.NeedsReview,
            new DateOnly(2026, 6, 1), 100.00m, []).ConfigureAwait(true);
        await SeedReceiptAsync(owner, "ICA Maxi Lindhagen", ReceiptStatus.Processing,
            new DateOnly(2026, 6, 2), 999.00m, []).ConfigureAwait(true);
        await SeedReceiptAsync(stranger, "ICA Maxi Lindhagen", ReceiptStatus.Confirmed,
            new DateOnly(2026, 3, 3), 999.00m, []).ConfigureAwait(true);

        var snapshot = await ReadAsync(owner, shop).ConfigureAwait(true);

        Assert.NotNull(snapshot);
        Assert.Equal("ICA Maxi Lindhagen", snapshot!.Name);
        Assert.Equal("Lindhagensgatan 76", snapshot.Address);
        Assert.Equal("Stockholm", snapshot.City);
        Assert.Equal("SE", snapshot.CountryCode);
        Assert.Equal("SEK", snapshot.CurrencyCode);
        Assert.Equal(3, snapshot.Visits);
        Assert.Equal(600.00m, snapshot.TotalSpent);
        Assert.Equal(new DateOnly(2026, 1, 8), snapshot.FirstVisit);
        Assert.Equal(new DateOnly(2026, 7, 27), snapshot.LastVisit);
    }

    [RequiresSqlServerFact]
    public async Task The_usual_items_are_grouped_by_description_most_frequent_first_with_the_latest_price()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("Willys Hornsberg", address: null, city: null)
            .ConfigureAwait(true);

        await SeedReceiptAsync(owner, "Willys Hornsberg", ReceiptStatus.Confirmed,
            new DateOnly(2026, 5, 1), 50m, [("Mjölk", 15.00m), ("Ägg", 40.00m)]).ConfigureAwait(true);
        await SeedReceiptAsync(owner, "Willys Hornsberg", ReceiptStatus.Confirmed,
            new DateOnly(2026, 6, 1), 50m, [("Mjölk", 16.50m)]).ConfigureAwait(true);
        await SeedReceiptAsync(owner, "Willys Hornsberg", ReceiptStatus.Confirmed,
            new DateOnly(2026, 7, 1), 50m, [("Mjölk", 17.90m)]).ConfigureAwait(true);

        var snapshot = await ReadAsync(owner, shop, usualItemLimit: 3).ConfigureAwait(true);

        Assert.NotNull(snapshot);
        Assert.Equal(2, snapshot!.UsualItems.Count);

        var milk = snapshot.UsualItems[0];
        Assert.Equal("Mjölk", milk.Description);
        Assert.Equal(3, milk.TimesBought);
        Assert.Equal(17.90m, milk.LastPrice);

        Assert.Equal("Ägg", snapshot.UsualItems[1].Description);
        Assert.Equal(1, snapshot.UsualItems[1].TimesBought);
    }

    [RequiresSqlServerFact]
    public async Task Automatically_saved_items_contribute_to_usual_items_without_review()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var name = $"Lidl {Guid.NewGuid():N}";
        var shop = await SeedMerchantAsync(name, address: null, city: null).ConfigureAwait(true);

        await SeedReceiptAsync(owner, name, ReceiptStatus.Confirmed,
            new DateOnly(2026, 5, 1), 50m, [("Mjölk", 15.00m)]).ConfigureAwait(true);
        await SeedReceiptAsync(owner, name, ReceiptStatus.NeedsReview,
            new DateOnly(2026, 6, 1), 50m, [("Mjölk", 16.50m), ("Ägg", 40.00m)]).ConfigureAwait(true);

        var snapshot = await ReadAsync(owner, shop).ConfigureAwait(true);

        Assert.NotNull(snapshot);

        Assert.Equal(2, snapshot!.UsualItems.Count);
        var milk = snapshot.UsualItems[0];

        Assert.Equal("Mjölk", milk.Description);
        Assert.Equal(2, milk.TimesBought);
        Assert.Equal(16.50m, milk.LastPrice);
    }

    [RequiresSqlServerFact]
    public async Task Incomplete_saved_amounts_do_not_reduce_the_average_basket_as_if_they_were_zero()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var name = $"Incomplete {Guid.NewGuid():N}";
        var shop = await SeedMerchantAsync(name, address: null, city: null).ConfigureAwait(true);
        await SeedReceiptAsync(owner, name, ReceiptStatus.NeedsReview,
            new DateOnly(2026, 7, 25), 100m, []).ConfigureAwait(true);
        await SeedReceiptAsync(owner, name, ReceiptStatus.NeedsReview,
            new DateOnly(2026, 7, 26), 200m, []).ConfigureAwait(true);
        await using (var context = _database.CreateContext())
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE Receipts SET TotalAmount = NULL WHERE UserId = {owner} AND TotalAmount = 200");
        }
        var snapshot = await ReadAsync(owner, shop).ConfigureAwait(true);
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot.Visits);
        Assert.Equal(100m, snapshot.TotalSpent);
    }

    [RequiresSqlServerFact]
    public async Task The_usual_item_list_is_capped_at_the_limit_it_is_given()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var name = $"Hemköp {Guid.NewGuid():N}";
        var shop = await SeedMerchantAsync(name, address: null, city: null).ConfigureAwait(true);

        await SeedReceiptAsync(owner, name, ReceiptStatus.Confirmed, new DateOnly(2026, 5, 1),
            50m, [("A", 1m), ("B", 2m), ("C", 3m), ("D", 4m)]).ConfigureAwait(true);

        var snapshot = await ReadAsync(owner, shop, usualItemLimit: 2).ConfigureAwait(true);

        Assert.NotNull(snapshot);
        Assert.Equal(2, snapshot!.UsualItems.Count);
    }

    [RequiresSqlServerFact]
    public async Task A_merchant_id_that_names_no_row_is_nothing()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var snapshot = await ReadAsync(owner, MerchantId.New()).ConfigureAwait(true);

        Assert.Null(snapshot);
    }

    [RequiresSqlServerFact]
    public async Task A_merchant_the_caller_has_never_shopped_at_is_nothing_even_though_the_row_exists()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);

        var name = $"Coop Konsum {Guid.NewGuid():N}";
        var shop = await SeedMerchantAsync(name, address: null, city: null).ConfigureAwait(true);

        await SeedReceiptAsync(stranger, name, ReceiptStatus.Confirmed,
            new DateOnly(2026, 4, 4), 10m, []).ConfigureAwait(true);

        var snapshot = await ReadAsync(owner, shop).ConfigureAwait(true);

        Assert.Null(snapshot);
    }

    [RequiresSqlServerFact]
    public async Task The_receipt_reads_take_no_blob_column()
    {
        await using var context = _database.CreateContext();

        var receipts = SqlMerchantInsightsReadModel
            .CountedReceipts(context, Guid.NewGuid(), MerchantId.New())
            .ToQueryString();
        var items = SqlMerchantInsightsReadModel
            .UsualItemRows(context, Guid.NewGuid(), MerchantId.New())
            .ToQueryString();

        foreach (var sql in new[] { receipts, items })
        {
            Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("Thumbnail", sql, StringComparison.Ordinal);
        }

        Assert.Contains("ReceiptItems", items, StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task Month_filter_applies_to_both_totals_and_usual_items()
    {
        var owner = await SeedUserAsync();
        var stranger = await SeedUserAsync();
        var name = $"Month shop {Guid.NewGuid():N}";
        var shop = await SeedMerchantAsync(name, null, null);
        await SeedReceiptAsync(owner, name, ReceiptStatus.NeedsReview, new DateOnly(2026, 7, 1), 10m, [("July item", 10m)]);
        await SeedReceiptAsync(owner, name, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 31), 20m, [("July item", 20m)]);
        await SeedReceiptAsync(owner, name, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 1), 30m, [("August item", 30m)]);
        await SeedReceiptAsync(stranger, name, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 15), 999m, [("Other owner", 999m)]);
        await using var context = _database.CreateContext();
        var row = await new SqlMerchantInsightsReadModel(context).FindAsync(owner, shop, 5,
            from: new DateOnly(2026, 7, 1), to: new DateOnly(2026, 7, 31));
        Assert.NotNull(row);
        Assert.Equal(30m, row.TotalSpent);
        Assert.Equal(2, row.Visits);
        Assert.Equal("July item", Assert.Single(row.UsualItems).Description);
        Assert.Equal(3, (await ReadAsync(owner, shop))!.Visits);
    }

    private async Task<MerchantSpendingSnapshotForTest?> ReadAsync(
        Guid userId,
        MerchantId merchantId,
        int usualItemLimit = 5)
    {
        await using var context = _database.CreateContext();

        var snapshot = await new SqlMerchantInsightsReadModel(context)
            .FindAsync(userId, merchantId, usualItemLimit)
            .ConfigureAwait(true);

        return snapshot is null
            ? null
            : new MerchantSpendingSnapshotForTest(
                snapshot.Name,
                snapshot.Address,
                snapshot.City,
                snapshot.CountryCode,
                snapshot.CurrencyCode,
                snapshot.TotalSpent,
                snapshot.Visits,
                snapshot.FirstVisit,
                snapshot.LastVisit,
                [.. snapshot.UsualItems]);
    }

    private async Task<MerchantId> SeedMerchantAsync(string name, string? address, string? city)
    {
        var merchant = Merchant.FirstSeen(MerchantName.From(name), Noon);

        merchant.DescribeAddress(address, postalCode: null, city, CountryCode.From("SE"));

        await using var context = _database.CreateContext();

        context.Merchants.Add(merchant);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return merchant.Id;
    }

    private async Task SeedReceiptAsync(
        Guid userId,
        string merchantName,
        ReceiptStatus status,
        DateOnly date,
        decimal total,
        IReadOnlyList<(string Description, decimal UnitPrice)> items)
    {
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
                TransactionDate = ExtractedField<DateOnly>.Extracted(date, 0.98m),
                Total = ExtractedField<Money>.Extracted(Money.From(total, "SEK"), 0.98m),
                Items =
                [
                    .. items.Select(item =>
                        new ReceiptItemReading(
                            ReceiptItemValues.From(item.Description, unitPrice: item.UnitPrice),
                            0.9m)),
                ],
            },
            Noon.AddSeconds(3));

        await using (var writeContext = _database.CreateContext())
        {
            var merchant = await writeContext.Merchants
                .SingleAsync(m => m.NormalisedKey == MerchantName.From(merchantName).NormalisedKey)
                .ConfigureAwait(true);

            receipt.FileUnder(merchant, Noon.AddSeconds(4));

            if (status is not ReceiptStatus.Processing)
            {
                receipt.CompleteExtraction(Noon.AddSeconds(5));
            }

            if (status is ReceiptStatus.Confirmed)
            {
                receipt.Confirm(Noon.AddSeconds(6));
            }

            writeContext.Receipts.Add(receipt);

            await writeContext.SaveChangesAsync().ConfigureAwait(true);
        }
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"merchant-insights-{id:N}@kvitton.test";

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

    private sealed record MerchantSpendingSnapshotForTest(
        string Name,
        string? Address,
        string? City,
        string? CountryCode,
        string? CurrencyCode,
        decimal TotalSpent,
        int Visits,
        DateOnly? FirstVisit,
        DateOnly? LastVisit,
        IReadOnlyList<Application.Merchants.MerchantUsualItem> UsualItems);
}
