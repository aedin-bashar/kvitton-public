using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminMerchantStoreTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 21, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AdminMerchantStoreTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task An_id_that_names_no_row_finds_nothing()
    {
        await using var context = _database.CreateContext();

        var found = await new SqlAdminMerchantStore(context)
            .FindAsync(MerchantId.New())
            .ConfigureAwait(true);

        Assert.Null(found);
    }

    [RequiresSqlServerFact]
    public async Task A_merge_re_points_receipts_and_rules_then_deletes_the_duplicate()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var categoryId = await AnyCategoryIdAsync().ConfigureAwait(true);

        var survivor = await SeedMerchantAsync($"{run} Willys").ConfigureAwait(true);
        var duplicate = await SeedMerchantAsync($"{run} Willys AB").ConfigureAwait(true);

        var live = await SeedReceiptUnderAsync(owner, $"{run} Willys AB", softDeleted: false).ConfigureAwait(true);
        var gone = await SeedReceiptUnderAsync(owner, $"{run} Willys AB", softDeleted: true).ConfigureAwait(true);

        await SeedUserRuleAsync(owner, categoryId, $"{run} Willys AB").ConfigureAwait(true);

        MerchantMergeCounts counts;

        await using (var context = _database.CreateContext())
        {
            var store = new SqlAdminMerchantStore(context);
            var survivorRow = await store.FindAsync(survivor).ConfigureAwait(true);
            var duplicateRow = await store.FindAsync(duplicate).ConfigureAwait(true);

            new SqlAuditLog(context).Add(NewAuditLogEntry.For(
                action: "admin.merchant.merged",
                targetType: "Merchant",
                targetId: survivor.ToString(),
                detail: "merge",
                actorEmail: "chefen@kvitton.test",
                occurredAtUtc: Noon));

            counts = await store.MergeAsync(survivorRow!, duplicateRow!).ConfigureAwait(true);
        }

        Assert.Equal(2, counts.ReceiptsRepointed);
        Assert.Equal(1, counts.RulesRepointed);

        await using (var check = _database.CreateContext())
        {
            Assert.Null(await check.Merchants.FirstOrDefaultAsync(m => m.Id == duplicate).ConfigureAwait(true));

            var liveMerchant = await check.Receipts
                .Where(r => r.Id == live)
                .Select(r => r.MerchantId)
                .SingleAsync()
                .ConfigureAwait(true);
            Assert.Equal(survivor, liveMerchant);

            var goneMerchant = await check.Receipts
                .IgnoreQueryFilters()
                .Where(r => r.Id == gone)
                .Select(r => r.MerchantId)
                .SingleAsync()
                .ConfigureAwait(true);
            Assert.Equal(survivor, goneMerchant);

            var rulePattern = await check.CategoryRules
                .Where(rule => rule.Scope == CategoryRuleScope.User && rule.UserId == owner)
                .Select(rule => rule.Pattern)
                .SingleAsync()
                .ConfigureAwait(true);
            Assert.Equal(MerchantName.From($"{run} Willys").NormalisedKey, rulePattern);

            var auditRows = await check.Set<AuditLogEntry>()
                .CountAsync(row => row.TargetId == survivor.ToString())
                .ConfigureAwait(true);
            Assert.Equal(1, auditRows);
        }
    }

    private async Task<MerchantId> SeedMerchantAsync(string name)
    {
        var merchant = Merchant.FirstSeen(MerchantName.From(name), Noon);

        await using var context = _database.CreateContext();
        context.Merchants.Add(merchant);
        await context.SaveChangesAsync().ConfigureAwait(true);

        return merchant.Id;
    }

    private async Task<ReceiptId> SeedReceiptUnderAsync(Guid userId, string merchantName, bool softDeleted)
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

        var entry = context.Receipts.Add(receipt);

        if (softDeleted)
        {
            entry.Property("DeletedAtUtc").CurrentValue = Noon.AddSeconds(6);
        }

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task SeedUserRuleAsync(Guid userId, CategoryId categoryId, string merchantName)
    {
        var rule = CategoryRule.CreateUserRule(
            CategoryRuleId.New(),
            userId,
            categoryId,
            MerchantName.From(merchantName).NormalisedKey,
            Noon);

        await using var context = _database.CreateContext();
        context.CategoryRules.Add(rule);
        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task<CategoryId> AnyCategoryIdAsync()
    {
        await using var context = _database.CreateContext();

        var id = await context.Categories
            .Select(category => category.Id)
            .FirstAsync()
            .ConfigureAwait(true);

        return id;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"admin-merge-{id:N}@kvitton.test";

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
