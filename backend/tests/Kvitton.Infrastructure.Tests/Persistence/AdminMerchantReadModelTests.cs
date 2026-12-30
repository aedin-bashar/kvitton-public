using Kvitton.Application.Admin;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminMerchantReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 21, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AdminMerchantReadModelTests(SqlServerDatabase database) => _database = database;

    [Fact]
    public void The_page_query_counts_receipts_and_touches_no_blob_table()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>().UseSqlServer().Options;
        using var context = new KvittonDbContext(options);

        var sql = SqlAdminMerchantReadModel.Page(
                context,
                SqlAdminMerchantReadModel.Matching(context, AdminMerchantFilter.All, search: null),
                skip: 0,
                take: 25)
            .ToQueryString();

        Assert.Contains("[Merchants]", sql, StringComparison.Ordinal);
        Assert.Contains("COUNT(*)", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task It_narrows_to_the_geocoding_failures_when_asked()
    {
        var run = Guid.NewGuid().ToString("N")[..8];

        await SeedMerchantAsync($"{run} Success shop", MerchantGeocodeStatus.Success).ConfigureAwait(true);
        var notFound = await SeedMerchantAsync($"{run} Missing shop", MerchantGeocodeStatus.NotFound).ConfigureAwait(true);
        var failed = await SeedMerchantAsync($"{run} Unreachable shop", MerchantGeocodeStatus.Failed).ConfigureAwait(true);

        var page = await ListAsync(new AdminMerchantListCriteria(
            AdminMerchantFilter.GeocodingFailures, $"{run} ", Skip: 0, Take: 50)).ConfigureAwait(true);

        var ids = page.Rows.Select(row => row.Id).ToHashSet();
        Assert.Contains(notFound, ids);
        Assert.Contains(failed, ids);
        Assert.All(
            page.Rows,
            row => Assert.True(
                row.GeocodeStatus is MerchantGeocodeStatus.NotFound or MerchantGeocodeStatus.Failed));
    }

    [RequiresSqlServerFact]
    public async Task It_matches_a_substring_of_the_canonical_name()
    {
        var run = Guid.NewGuid().ToString("N")[..8];

        await SeedMerchantAsync($"{run} ICA Maxi Sickla", MerchantGeocodeStatus.NotAttempted).ConfigureAwait(true);
        await SeedMerchantAsync($"{run} Coop Forum", MerchantGeocodeStatus.NotAttempted).ConfigureAwait(true);

        var page = await ListAsync(new AdminMerchantListCriteria(
            AdminMerchantFilter.All, $"{run} ica maxi", Skip: 0, Take: 50)).ConfigureAwait(true);

        var row = Assert.Single(page.Rows);
        Assert.Contains("ICA Maxi", row.CanonicalName, StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task A_row_carries_the_receipt_count_and_the_page_orders_by_name()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var shop = await SeedMerchantAsync($"{run} Willys", MerchantGeocodeStatus.NotAttempted).ConfigureAwait(true);
        await SeedMerchantAsync($"{run} Apoteket", MerchantGeocodeStatus.NotAttempted).ConfigureAwait(true);

        await SeedReceiptUnderAsync(owner, $"{run} Willys").ConfigureAwait(true);
        await SeedReceiptUnderAsync(owner, $"{run} Willys").ConfigureAwait(true);

        var page = await ListAsync(new AdminMerchantListCriteria(
            AdminMerchantFilter.All, $"{run} ", Skip: 0, Take: 50)).ConfigureAwait(true);

        Assert.Equal(2, page.TotalCount);
        Assert.Equal(
            [$"{run} Apoteket", $"{run} Willys"],
            page.Rows.Select(row => row.CanonicalName).ToArray());
        Assert.Equal(2, page.Rows.Single(row => row.Id == shop).ReceiptCount);
    }

    private async Task<AdminMerchantPage> ListAsync(AdminMerchantListCriteria criteria)
    {
        await using var context = _database.CreateContext();

        return await new SqlAdminMerchantReadModel(context).ListAsync(criteria).ConfigureAwait(true);
    }

    private async Task<MerchantId> SeedMerchantAsync(string name, MerchantGeocodeStatus status)
    {
        var merchant = Merchant.FirstSeen(MerchantName.From(name), Noon);

        switch (status)
        {
            case MerchantGeocodeStatus.Success:
                merchant.RecordGeocodeSuccess(59m, 18m, Noon);
                break;
            case MerchantGeocodeStatus.NotFound:
                merchant.RecordGeocodeNotFound();
                break;
            case MerchantGeocodeStatus.Failed:
                merchant.RecordGeocodeFailure();
                break;
            default:
                break;
        }

        await using var context = _database.CreateContext();
        context.Merchants.Add(merchant);
        await context.SaveChangesAsync().ConfigureAwait(true);

        return merchant.Id;
    }

    private async Task SeedReceiptUnderAsync(Guid userId, string merchantName)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);
        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From(merchantName), 0.97m, merchantName),
                Total = ExtractedField<Money>.Extracted(Money.From(199m, "SEK"), 0.98m),
            },
            Noon.AddSeconds(3));

        await using var context = _database.CreateContext();

        var merchant = await context.Merchants
            .SingleAsync(m => m.NormalisedKey == MerchantName.From(merchantName).NormalisedKey)
            .ConfigureAwait(true);

        receipt.FileUnder(merchant, Noon.AddSeconds(4));
        receipt.CompleteExtraction(Noon.AddSeconds(5));

        context.Receipts.Add(receipt);
        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"admin-merchant-{id:N}@kvitton.test";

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
