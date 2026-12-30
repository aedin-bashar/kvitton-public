using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Configurations;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class MerchantRoundTripTests
{
    private static readonly DateTimeOffset Noon = new(2026, 7, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public MerchantRoundTripTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_merchant_survives_the_round_trip_whole()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("WILLY:S"), Noon);

        merchant.DescribeAddress(
            "Katrinelundsvägen 5",
            "212 45",
            "Malmö",
            CountryCode.From("SWE"));

        await using (var writer = _database.CreateContext())
        {
            writer.Merchants.Add(merchant);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        var stored = await ReadAsync(merchant.Id).ConfigureAwait(true);

        Assert.Equal("WILLY:S", stored.CanonicalName);
        Assert.Equal("willy s", stored.NormalisedKey);
        Assert.Equal("Katrinelundsvägen 5", stored.Address);
        Assert.Equal("212 45", stored.PostalCode);
        Assert.Equal("Malmö", stored.City);
        Assert.Equal("SE", stored.Country!.Value);
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, stored.GeocodeStatus);
        Assert.Equal(Noon, stored.CreatedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task Two_merchants_cannot_share_a_key()
    {
        await using var context = _database.CreateContext();

        context.Merchants.Add(Merchant.FirstSeen(MerchantName.From("ICA Maxi"), Noon));
        context.Merchants.Add(Merchant.FirstSeen(MerchantName.From("ica  maxi"), Noon));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => context.SaveChangesAsync()).ConfigureAwait(true);
    }

    [RequiresSqlServerFact]
    public async Task The_columns_a_geocoder_will_fill_are_already_there()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("Coop Nära"), Noon);

        await using (var writer = _database.CreateContext())
        {
            writer.Merchants.Add(merchant);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        var geocoded = await reader.Database
            .SqlQuery<int>(
                $"""
                 SELECT COUNT(*) AS Value FROM Merchants
                 WHERE Id = {merchant.Id.Value}
                   AND Latitude IS NULL AND Longitude IS NULL AND GeocodedAtUtc IS NULL
                 """)
            .SingleAsync()
            .ConfigureAwait(true);

        Assert.Equal(1, geocoded);
    }

    [RequiresSqlServerFact]
    public async Task A_geocoded_merchant_does_not_take_a_later_receipt_s_address()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("Systembolaget Söder"), Noon);

        merchant.DescribeAddress(null, null, "Malmö", null);

        await using (var writer = _database.CreateContext())
        {
            writer.Merchants.Add(merchant);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var editor = _database.CreateContext())
        {
            var geocoded = await editor.Merchants
                .SingleAsync(candidate => candidate.Id == merchant.Id)
                .ConfigureAwait(true);

            geocoded.RecordGeocodeSuccess(55.604040m, 13.001080m, Noon.AddMinutes(1));

            Assert.Equal(MerchantGeocodeStatus.Success, geocoded.GeocodeStatus);

            geocoded.DescribeAddress("Storgatan 1", "111 22", "Umeå", CountryCode.From("SE"));

            await editor.SaveChangesAsync().ConfigureAwait(true);
        }

        var stored = await ReadAsync(merchant.Id).ConfigureAwait(true);

        Assert.Null(stored.Address);
        Assert.Null(stored.PostalCode);
        Assert.Null(stored.Country);
        Assert.Equal("Malmö", stored.City);
        Assert.Equal(55.604040m, stored.Latitude);
        Assert.Equal(13.001080m, stored.Longitude);
        Assert.Equal(Noon.AddMinutes(1), stored.GeocodedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task A_failed_merchant_can_still_be_described_and_later_succeeds()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("Coop Konsum"), Noon);

        await using (var writer = _database.CreateContext())
        {
            writer.Merchants.Add(merchant);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var firstAttempt = _database.CreateContext())
        {
            var loaded = await firstAttempt.Merchants
                .SingleAsync(candidate => candidate.Id == merchant.Id)
                .ConfigureAwait(true);

            loaded.RecordGeocodeFailure();

            await firstAttempt.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var retry = _database.CreateContext())
        {
            var loaded = await retry.Merchants
                .SingleAsync(candidate => candidate.Id == merchant.Id)
                .ConfigureAwait(true);

            Assert.Equal(MerchantGeocodeStatus.Failed, loaded.GeocodeStatus);

            loaded.DescribeAddress("Södra Förstadsgatan 1", "211 43", "Malmö", CountryCode.From("SE"));
            loaded.RecordGeocodeSuccess(55.604040m, 13.001080m, Noon.AddMinutes(2));

            await retry.SaveChangesAsync().ConfigureAwait(true);
        }

        var stored = await ReadAsync(merchant.Id).ConfigureAwait(true);

        Assert.Equal(MerchantGeocodeStatus.Success, stored.GeocodeStatus);
        Assert.Equal("Södra Förstadsgatan 1", stored.Address);
        Assert.Equal(55.604040m, stored.Latitude);
        Assert.Equal(13.001080m, stored.Longitude);
    }

    [RequiresSqlServerFact]
    public async Task A_merchant_is_found_by_its_key()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("Hemköp"), Noon);

        await using (var writer = _database.CreateContext())
        {
            writer.Merchants.Add(merchant);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var context = _database.CreateContext();

        var found = await new SqlMerchantRepository(context)
            .FindByKeyAsync("hemköp")
            .ConfigureAwait(true);

        Assert.Equal(merchant.Id, found!.Id);
    }

    [RequiresSqlServerFact]
    public async Task A_key_nobody_has_used_answers_nothing()
    {
        await using var context = _database.CreateContext();

        var found = await new SqlMerchantRepository(context)
            .FindByKeyAsync("a shop that has never printed a receipt")
            .ConfigureAwait(true);

        Assert.Null(found);
    }

    [RequiresSqlServerFact]
    public async Task The_shops_with_these_ids_come_back_and_an_id_naming_none_is_simply_absent()
    {
        var run = Guid.NewGuid().ToString("N");
        var first = Merchant.FirstSeen(MerchantName.From($"Coop {run}"), Noon);
        var second = Merchant.FirstSeen(MerchantName.From($"Willys {run}"), Noon);
        var third = Merchant.FirstSeen(MerchantName.From($"Lidl {run}"), Noon);

        await using (var writer = _database.CreateContext())
        {
            writer.Merchants.AddRange(first, second, third);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var context = _database.CreateContext();

        var found = await new SqlMerchantRepository(context)
            .ListByIdsAsync([first.Id, third.Id, MerchantId.New()])
            .ConfigureAwait(true);

        Assert.Equal(2, found.Count);
        Assert.Contains(found, merchant => merchant.Id == first.Id);
        Assert.Contains(found, merchant => merchant.Id == third.Id);
        Assert.DoesNotContain(found, merchant => merchant.Id == second.Id);

        Assert.Empty(context.ChangeTracker.Entries<Merchant>());
    }

    [RequiresSqlServerFact]
    public async Task Asking_for_no_shops_reads_nothing()
    {
        await using var context = _database.CreateContext();

        Assert.Empty(await new SqlMerchantRepository(context).ListByIdsAsync([]).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_merchant_staged_in_this_unit_of_work_is_found_before_it_is_saved()
    {
        await using var context = _database.CreateContext();

        var repository = new SqlMerchantRepository(context);
        var staged = Merchant.FirstSeen(MerchantName.From("Kjell & Company"), Noon);

        repository.Add(staged);

        var found = await repository.FindByKeyAsync("kjell company").ConfigureAwait(true);

        Assert.Same(staged, found);
    }

    [RequiresSqlServerFact]
    public async Task Adding_a_merchant_writes_no_row_until_the_unit_of_work_commits()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("Kronans Apotek"), Noon);

        await using (var context = _database.CreateContext())
        {
            new SqlMerchantRepository(context).Add(merchant);
        }

        await using var reader = _database.CreateContext();

        Assert.False(
            await reader.Merchants
                .AnyAsync(candidate => candidate.Id == merchant.Id)
                .ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_comes_back_filed_under_its_shop()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var merchant = Merchant.FirstSeen(MerchantName.From("Willys Katrinelund"), Noon);
        var receipt = ReadReceipt(owner, "Willys Katrinelund");

        await using (var writer = _database.CreateContext())
        {
            writer.Merchants.Add(merchant);
            writer.Receipts.Add(receipt);

            receipt.FileUnder(merchant, Noon.AddSeconds(16));

            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        var stored = await reader.Receipts
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == receipt.Id)
            .ConfigureAwait(true);

        Assert.Equal(merchant.Id, stored.MerchantId);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_filed_under_nothing_stores_null()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var receipt = ReadReceipt(owner, "Ingen butik alls");

        await using (var writer = _database.CreateContext())
        {
            writer.Receipts.Add(receipt);
            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        var stored = await reader.Receipts
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == receipt.Id)
            .ConfigureAwait(true);

        Assert.Null(stored.MerchantId);
    }

    [RequiresSqlServerFact]
    public async Task A_merchant_that_receipts_are_filed_under_cannot_be_deleted()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var merchant = Merchant.FirstSeen(MerchantName.From("Lidl"), Noon);
        var receipt = ReadReceipt(owner, "Lidl");

        await using (var writer = _database.CreateContext())
        {
            writer.Merchants.Add(merchant);
            writer.Receipts.Add(receipt);

            receipt.FileUnder(merchant, Noon.AddSeconds(16));

            await writer.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var remover = _database.CreateContext();

        remover.Merchants.Remove(
            await remover.Merchants
                .SingleAsync(candidate => candidate.Id == merchant.Id)
                .ConfigureAwait(true));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => remover.SaveChangesAsync()).ConfigureAwait(true);
    }

    private async Task<Merchant> ReadAsync(MerchantId id)
    {
        await using var context = _database.CreateContext();

        return await context.Merchants
            .AsNoTracking()
            .SingleAsync(merchant => merchant.Id == id)
            .ConfigureAwait(true);
    }

    private static Receipt ReadReceipt(Guid userId, string merchantName)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon);
        receipt.BeginProcessing(Noon.AddSeconds(10));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From(merchantName),
                    0.971m,
                    merchantName),
            },
            Noon.AddSeconds(15));

        return receipt;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"merchant-{id:N}@kvitton.test";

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
