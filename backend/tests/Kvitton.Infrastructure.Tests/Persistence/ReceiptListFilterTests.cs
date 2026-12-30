using Kvitton.Application.Receipts;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class ReceiptListFilterTests(SqlServerDatabase database)
{
    private static readonly DateTimeOffset Noon = new(2026, 7, 2, 12, 0, 0, TimeSpan.Zero);

    [RequiresSqlServerFact]
    public async Task A_merchant_filter_lists_only_that_merchants_receipts_and_counts_them()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var dressmann = await SeedMerchantAsync("Dressmann").ConfigureAwait(true);
        var willys = await SeedMerchantAsync("Willys").ConfigureAwait(true);
        var wanted = await SeedReceiptAsync(owner, dressmann).ConfigureAwait(true);
        await SeedReceiptAsync(owner, willys).ConfigureAwait(true);

        await using var context = database.CreateContext();
        var repository = new SqlReceiptRepository(context);

        var filtered = await repository
            .ListAsync(owner, null, default, ReceiptListOrder.NewestFirst, 0, 25, merchant: dressmann.Id)
            .ConfigureAwait(true);
        var all = await repository
            .ListAsync(owner, null, default, ReceiptListOrder.NewestFirst, 0, 25)
            .ConfigureAwait(true);

        Assert.Equal(wanted, Assert.Single(filtered.Items).Id);
        Assert.Equal(1, filtered.TotalCount);
        Assert.Equal(2, all.TotalCount);
    }

    [RequiresSqlServerFact]
    public async Task A_merchant_filter_never_reaches_another_users_receipts()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("Dressmann").ConfigureAwait(true);
        await SeedReceiptAsync(stranger, shop).ConfigureAwait(true);

        await using var context = database.CreateContext();

        var page = await new SqlReceiptRepository(context)
            .ListAsync(owner, null, default, ReceiptListOrder.NewestFirst, 0, 25, merchant: shop.Id)
            .ConfigureAwait(true);

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
    }

    [RequiresSqlServerFact]
    public async Task A_text_search_matches_the_merchant_name_as_typed()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var wanted = await SeedReceiptAsync(owner, await SeedMerchantAsync("Dressmann").ConfigureAwait(true))
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, await SeedMerchantAsync("Willys").ConfigureAwait(true), 53.41m, "Bröd")
            .ConfigureAwait(true);

        var page = await ListAsync(owner, "dress").ConfigureAwait(true);

        Assert.Equal(wanted, Assert.Single(page.Items).Id);
        Assert.Equal(1, page.TotalCount);
    }

    [RequiresSqlServerFact]
    public async Task A_text_search_matches_an_item_and_an_amount()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("Clas Ohlson").ConfigureAwait(true);
        var batteries = await SeedReceiptAsync(owner, shop, 89m, "Batterier AA 4-pack").ConfigureAwait(true);
        var lamp = await SeedReceiptAsync(owner, shop, 742.50m, "Lampa").ConfigureAwait(true);

        Assert.Equal(batteries, Assert.Single((await ListAsync(owner, "batteri").ConfigureAwait(true)).Items).Id);
        Assert.Equal(lamp, Assert.Single((await ListAsync(owner, "742").ConfigureAwait(true)).Items).Id);
        Assert.Equal(lamp, Assert.Single((await ListAsync(owner, "742,50").ConfigureAwait(true)).Items).Id);
    }

    [RequiresSqlServerFact]
    public async Task A_text_search_never_reaches_another_users_receipts()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);
        await SeedReceiptAsync(stranger, await SeedMerchantAsync("Dressmann").ConfigureAwait(true))
            .ConfigureAwait(true);

        var page = await ListAsync(owner, "dress").ConfigureAwait(true);

        Assert.Empty(page.Items);
    }

    private async Task<ReceiptListPage> ListAsync(Guid owner, string query)
    {
        await using var context = database.CreateContext();

        return await new SqlReceiptRepository(context)
            .ListAsync(
                owner,
                null,
                default,
                ReceiptListOrder.NewestFirst,
                0,
                25,
                search: ReceiptTextSearch.From(query))
            .ConfigureAwait(true);
    }

    private async Task<Merchant> SeedMerchantAsync(string name)
    {
        var merchant = Merchant.FirstSeen(MerchantName.From($"{name} {Guid.NewGuid():N}"), Noon);

        await using var context = database.CreateContext();

        context.Merchants.Add(merchant);
        await context.SaveChangesAsync().ConfigureAwait(true);

        return merchant;
    }

    private async Task<ReceiptId> SeedReceiptAsync(
        Guid userId,
        Merchant shop,
        decimal total = 549m,
        string item = "Jeans")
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
                Total = ExtractedField<Money>.Extracted(Money.From(total, "SEK"), 0.98m),
                Items =
                [
                    new ReceiptItemReading(ReceiptItemValues.From(item, 1m, total, total), 0.9m),
                ],
            },
            Noon.AddSeconds(3));

        await using var context = database.CreateContext();

        receipt.FileUnder(
            await context.Merchants.SingleAsync(m => m.Id == shop.Id).ConfigureAwait(true),
            Noon.AddSeconds(4));
        receipt.CompleteExtraction(Noon.AddSeconds(5));

        context.Receipts.Add(receipt);
        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();

        await using var context = database.CreateContext();

        context.Users.Add(new ApplicationUser($"merchant-filter-{id:N}@kvitton.test")
        {
            Id = id,
            UserName = $"merchant-filter-{id:N}@kvitton.test",
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }
}
