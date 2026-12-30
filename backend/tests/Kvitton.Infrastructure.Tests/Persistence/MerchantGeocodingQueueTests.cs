using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class MerchantGeocodingQueueTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 26, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public MerchantGeocodingQueueTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerTheory]
    [InlineData("SE-21432 MALMÖ", null, null)]
    [InlineData(null, "214 32", "Malmö")]
    public async Task Postal_shop_misses_settle_after_one_specific_lookup(string? address, string? postal, string? town)
    {
        var id = await SeedAsync(address is null ? "Structured Shop" : "Postal Shop", Noon,
            address, postal, town, MerchantGeocodeStatus.NotFound);
        await using var context = _database.CreateContext();
        var repository = new SqlMerchantRepository(context);
        var shop = Assert.Single(await repository.FindPendingGeocodingAsync(100), m => m.Id == id);
        shop.StructureAddressForGeocoding();
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, shop.GeocodeStatus);
        shop.RecordGeocodeNotFound(Noon);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        Assert.DoesNotContain(await repository.FindPendingGeocodingAsync(100), m => m.Id == id);
    }

    [RequiresSqlServerFact]
    public async Task An_old_miss_with_only_a_shop_name_is_retried_only_once()
    {
        const string name = "ICA Maxi Malmö Angsvagen";
        var id = await SeedAsync(name, Noon, name, status: MerchantGeocodeStatus.NotFound);
        await using var context = _database.CreateContext();
        var repository = new SqlMerchantRepository(context);
        var shop = Assert.Single(await repository.FindPendingGeocodingAsync(100), m => m.Id == id);
        shop.StructureAddressForGeocoding();
        shop.RecordGeocodeNotFound(Noon);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        Assert.DoesNotContain(await repository.FindPendingGeocodingAsync(100), m => m.Id == id);
    }

    [RequiresSqlServerFact]
    public async Task An_old_structured_centre_miss_is_retried_only_once()
    {
        var id = await SeedAsync("Old Centre", Noon, "Test Center", "21375", "Malmö", MerchantGeocodeStatus.NotFound);
        await using var context = _database.CreateContext();
        var repository = new SqlMerchantRepository(context);
        var queue = await repository.FindPendingGeocodingAsync(100);
        var shop = Assert.Single(queue, m => m.Id == id);
        shop.StructureAddressForGeocoding();
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, shop.GeocodeStatus);
        shop.RecordGeocodeNotFound(Noon);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        Assert.DoesNotContain(await repository.FindPendingGeocodingAsync(100), m => m.Id == id);
    }

    [RequiresSqlServerFact]
    public async Task A_never_attempted_merchant_with_an_address_is_in_the_queue()
    {
        var merchant = await SeedAsync("ICA Maxi", Noon.AddDays(-1), address: "Testgatan 1").ConfigureAwait(true);

        var queue = await PendingAsync(merchant).ConfigureAwait(true);

        Assert.Equal([merchant], queue);
    }

    [RequiresSqlServerFact]
    public async Task A_previously_failed_merchant_is_still_in_the_queue()
    {
        var merchant = await SeedAsync(
            "Circle K",
            Noon.AddDays(-1),
            address: "Testgatan 1",
            status: MerchantGeocodeStatus.Failed).ConfigureAwait(true);

        var queue = await PendingAsync(merchant).ConfigureAwait(true);

        Assert.Equal([merchant], queue);
    }

    [RequiresSqlServerTheory]
    [InlineData(MerchantGeocodeStatus.Success)]
    [InlineData(MerchantGeocodeStatus.NotFound)]
    public async Task A_settled_merchant_is_not_in_the_queue(MerchantGeocodeStatus settled)
    {
        var merchant = await SeedAsync(
            "Already Settled " + settled,
            Noon.AddDays(-1),
            address: "Testgatan 1",
            status: settled).ConfigureAwait(true);

        Assert.Empty(await PendingAsync(merchant).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_merchant_with_no_address_part_at_all_is_excluded()
    {
        var merchant = await SeedAsync("No Address Yet", Noon.AddDays(-1)).ConfigureAwait(true);

        Assert.Empty(await PendingAsync(merchant).ConfigureAwait(true));
    }

    [RequiresSqlServerTheory]
    [InlineData("Partial Address (postal code)", null, "212 45", null)]
    [InlineData("Partial Address (city)", null, null, "Malmö")]
    public async Task A_merchant_with_only_one_part_of_an_address_is_still_in_the_queue(
        string name,
        string? address,
        string? postalCode,
        string? city)
    {
        var merchant = await SeedAsync(
            name,
            Noon.AddDays(-1),
            address: address,
            postalCode: postalCode,
            city: city).ConfigureAwait(true);

        Assert.Equal([merchant], await PendingAsync(merchant).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task The_oldest_merchant_comes_first()
    {
        var recent = await SeedAsync("Recent", Noon.AddDays(-1), address: "A").ConfigureAwait(true);
        var ancient = await SeedAsync("Ancient", Noon.AddDays(-30), address: "B").ConfigureAwait(true);

        var queue = await PendingAsync(recent, ancient).ConfigureAwait(true);

        Assert.Equal([ancient, recent], queue);
    }

    [RequiresSqlServerFact]
    public async Task A_batch_takes_the_front_of_the_queue()
    {
        var ids = new List<MerchantId>();

        for (var days = 1; days <= 3; days++)
        {
            ids.Add(await SeedAsync($"Shop {days}", Noon.AddDays(-days), address: "A").ConfigureAwait(true));
        }

        var whole = await QueueAsync(limit: 10_000).ConfigureAwait(true);

        Assert.True(whole.Count >= 3, "The queue should hold at least this test's three merchants.");

        var batch = await QueueAsync(limit: 2).ConfigureAwait(true);

        Assert.Equal(whole.Take(2), batch);
    }

    private async Task<List<MerchantId>> PendingAsync(params MerchantId[] mine)
    {
        var queue = await QueueAsync(limit: 10_000).ConfigureAwait(true);

        return [.. queue.Where(mine.Contains)];
    }

    private async Task<List<MerchantId>> QueueAsync(int limit)
    {
        await using var context = _database.CreateContext();

        return await SqlMerchantRepository
            .PendingGeocoding(context, limit)
            .Select(merchant => merchant.Id)
            .ToListAsync()
            .ConfigureAwait(true);
    }

    private async Task<MerchantId> SeedAsync(
        string name,
        DateTimeOffset createdAtUtc,
        string? address = null,
        string? postalCode = null,
        string? city = null,
        MerchantGeocodeStatus status = MerchantGeocodeStatus.NotAttempted)
    {
        var merchant = Merchant.FirstSeen(MerchantName.From(name), createdAtUtc);

        merchant.DescribeAddress(address, postalCode, city, country: null);

        switch (status)
        {
            case MerchantGeocodeStatus.Success:
                merchant.RecordGeocodeSuccess(1m, 1m, createdAtUtc);
                break;

            case MerchantGeocodeStatus.NotFound:
                merchant.RecordGeocodeNotFound();
                break;

            case MerchantGeocodeStatus.Failed:
                merchant.RecordGeocodeFailure();
                break;

            case MerchantGeocodeStatus.NotAttempted:
                break;
        }

        await using var context = _database.CreateContext();

        context.Merchants.Add(merchant);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return merchant.Id;
    }
}
