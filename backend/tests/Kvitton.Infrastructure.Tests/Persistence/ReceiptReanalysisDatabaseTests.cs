using Kvitton.Application.Receipts;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class ReceiptReanalysisDatabaseTests(SqlServerDatabase database)
{
    [RequiresSqlServerFact]
    public async Task Direct_reanalysis_persists_only_the_two_returned_rows()
    {
        await using var context = database.CreateContext();
        var owner = Guid.NewGuid();
        context.Users.Add(new ApplicationUser($"direct-{owner:N}@example.test") { Id = owner });
        var now = DateTimeOffset.UtcNow;
        var id = ReceiptId.New();
        var receipt = Receipt.Upload(id, owner, now);
        var reading = new ReceiptReading
        {
            Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK")),
            Items =
            [
                new(ReceiptItemValues.From("Orange", totalPrice: 24.61m), null),
                new(ReceiptItemValues.From("Coffee", totalPrice: 28.90m), null),
                new(ReceiptItemValues.From("Total", totalPrice: 53.41m), null),
                new(ReceiptItemValues.From("Paid Kontokort", totalPrice: 53.41m), null),
            ],
        };
        receipt.Queue(now);
        receipt.BeginProcessing(now);
        receipt.RecordExtraction(reading, now);
        receipt.CompleteExtraction(now);
        receipt.Confirm(now);
        context.Receipts.Add(receipt);
        await context.SaveChangesAsync();
        Assert.True(receipt.RequestReanalysis(now, manual: true));
        receipt.BeginProcessing(now);
        receipt.RecordExtraction(reading with
        {
            HasDirectItemList = true,
            Total = null,
            ItemCurrencyCode = "SEK",
            Items = [new(ReceiptItemValues.From("Juice", totalPrice: 24.51m), null), reading.Items[1]],
        }, now);
        receipt.CompleteExtraction(now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        var saved = await context.Receipts.Include(r => r.Items)
            .SingleAsync(r => r.UserId == owner && r.Id == id);
        Assert.Equal(ReceiptStatus.Confirmed, saved.Status);
        Assert.Equal(53.41m, saved.Total?.Value.Amount);
        Assert.Equal(new[] { "Juice", "Coffee" }, saved.Items.OrderBy(i => i.SortOrder).Select(i => i.Description));
    }

    [RequiresSqlServerFact]
    public async Task Manual_retry_completes_saved_rows_once_and_respects_later_deletion()
    {
        await using var context = database.CreateContext();
        var owner = Guid.NewGuid();
        context.Users.Add(new ApplicationUser($"basket-{owner:N}@example.test") { Id = owner });
        var now = DateTimeOffset.UtcNow;
        var receipt = Receipt.Upload(ReceiptId.New(), owner, now);
        var id = receipt.Id;
        var full = new ReceiptReading
        {
            Total = ExtractedField<Money>.Extracted(Money.From(28, "SEK")),
            Items = Enumerable.Range(1, 7).Select(i => new ReceiptItemReading(
                ReceiptItemValues.From($"Test {i}", totalPrice: i == 7 ? 6.77m : i), null)).ToArray(),
        };
        receipt.Queue(now);
        receipt.BeginProcessing(now);
        receipt.RecordExtraction(full with { Items = [full.Items[1], full.Items[4]] }, now);
        receipt.CompleteExtraction(now);
        receipt.Confirm(now);
        receipt.Reopen(now);
        var originalIds = receipt.Items.Select(i => i.Id).ToArray();
        context.Receipts.Add(receipt);

        async Task<Receipt> Reload()
        {
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            return await context.Receipts.Include(r => r.Items)
                .SingleAsync(r => r.UserId == owner && r.Id == id);
        }

        async Task Retry()
        {
            Assert.True(receipt.RequestReanalysis(now, manual: true));
            receipt = await Reload();
            receipt.BeginProcessing(now);
            receipt.RecordExtraction(full, now);
            receipt.RecordAnalysisMetadata(12, false, now);
            receipt.CompleteExtraction(now);
            receipt = await Reload();
        }

        receipt = await Reload();
        await Retry();
        await Retry();
        var rows = receipt.Items.OrderBy(i => i.SortOrder).ToArray();
        Assert.Equal(full.Items.Select(i => i.Values), rows.Select(i => i.Values));
        Assert.Equal(originalIds, new[] { rows[1].Id, rows[4].Id });
        Assert.True(receipt.AnalysisProtectedByUser);
        receipt.UpdateExtractedData(new ReceiptCorrections
        {
            Total = 28,
            CurrencyCode = "SEK",
            Items = rows.Skip(1).Select(i => new ReceiptItemCorrection(i.Id, i.Values)).ToArray(),
        }, now);
        await Retry();
        full = full with { HasDirectItemList = true };
        await Retry();
        Assert.True(receipt.ItemsRemovedByUser);
        Assert.Equal(6, receipt.Items.Count);
        Assert.DoesNotContain(receipt.Items, row => row.Id == rows[0].Id);
    }

    [RequiresSqlServerFact]
    public async Task Purchase_dates_filter_before_count_and_paging()
    {
        await using var context = database.CreateContext();
        var owner = Guid.NewGuid();
        context.Users.Add(new ApplicationUser($"dates-{owner:N}@example.test") { Id = owner });
        var now = DateTimeOffset.UtcNow;
        var start = new DateOnly(2026, 12, 1);
        var end = new DateOnly(2026, 12, 31);
        foreach (var date in new[] { start, end, start.AddDays(-1), end.AddDays(1) })
        {
            var receipt = Receipt.Upload(ReceiptId.New(), owner, now);
            receipt.Queue(now);
            receipt.BeginProcessing(now);
            receipt.RecordExtraction(new ReceiptReading
            {
                TransactionDate = ExtractedField<DateOnly>.Extracted(date),
            }, now);
            receipt.CompleteExtraction(now);
            context.Receipts.Add(receipt);
        }

        await context.SaveChangesAsync();
        var repository = new SqlReceiptRepository(context);
        var page = await repository.ListAsync(owner, null, default, ReceiptListOrder.NewestFirst,
            0, 1, from: start, to: end);
        Assert.Equal(2, page.TotalCount);
        Assert.InRange(Assert.Single(page.Items).PurchaseDate!.Value, start, end);
    }

    [RequiresSqlServerFact]
    public async Task Idle_scan_picks_only_an_unprotected_older_incomplete_receipt_with_an_image()
    {
        await using var context = database.CreateContext();
        var owner = Guid.NewGuid();
        context.Users.Add(new ApplicationUser($"idle-{owner:N}@example.test") { Id = owner });
        var now = DateTimeOffset.UtcNow;
        var store = new SqlReceiptImageStore(context);
        var candidates = new List<Receipt>();
        var shop = Merchant.FirstSeen(MerchantName.From("Testbutik"), now);
        shop.DescribeAddress("214 32 MALMÖ", null, null, null);
        context.Merchants.Add(shop);
        for (var index = 0; index < 8; index++)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), owner, now.AddMinutes(index));
            receipt.Queue(now);
            receipt.BeginProcessing(now);
            receipt.RecordExtraction(index is 3 or 4 or 5 or 6 ? new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From(index == 4 ? "Var attärsidé: s" : "Testbutik")),
                TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 12, 20)),
                Total = ExtractedField<Money>.Extracted(Money.From(77, "SEK")),
                Items = index == 5
                    ? [new(ReceiptItemValues.From("\u200eMottaset Kontokort", totalPrice: 77m), null)]
                    : [],
            } : new ReceiptReading(), now);
            if (index == 6)
            {
                receipt.FileUnder(shop, now);
            }
            receipt.RecordAnalysisMetadata(index == 1 ? 10 : 9, index < 4, now);
            receipt.CompleteExtraction(now);
            if (index == 2)
            {
                receipt.Confirm(now);
                receipt.Reopen(now);
            }
            context.Receipts.Add(receipt);
            if (index != 0)
            {
                store.Add(new NewReceiptImage(receipt.Id, [(byte)index], "image/jpeg", null, 1, 1, null, now));
            }
            context.Entry(receipt).Property(r => r.RequestedAnalysisRevision).CurrentValue = 6;
            candidates.Add(receipt);
        }

        await context.SaveChangesAsync();
        var repository = new SqlReceiptRepository(context);
        var ids = candidates.Select(r => r.Id).ToArray();
        var available = await repository.WithStoredImagesAsync(owner, ids);
        Assert.Equal(7, available.Count);
        Assert.DoesNotContain(ids[0], available);
        Assert.Empty(await repository.WithStoredImagesAsync(Guid.NewGuid(), ids));

        var next = await SqlReceiptRepository.FindReanalysisCandidateAsync(context, default);
        Assert.Equal(new QueuedReceipt(candidates[4].Id, owner), next);
        Assert.True(candidates[4].RequestReanalysis(now));
        await context.SaveChangesAsync();
        Assert.Equal(new QueuedReceipt(candidates[5].Id, owner),
            await SqlReceiptRepository.FindReanalysisCandidateAsync(context, default));
        Assert.True(candidates[5].RequestReanalysis(now));
        await context.SaveChangesAsync();
        Assert.Equal(new QueuedReceipt(candidates[^1].Id, owner),
            await SqlReceiptRepository.FindReanalysisCandidateAsync(context, default));
        Assert.True(candidates[^1].RequestReanalysis(now));
        await context.SaveChangesAsync();
        Assert.Equal(new QueuedReceipt(candidates[6].Id, owner),
            await SqlReceiptRepository.FindReanalysisCandidateAsync(context, default));
        Assert.True(candidates[6].RequestReanalysis(now, addressCandidate: shop));
        await context.SaveChangesAsync();
        Assert.Null(await SqlReceiptRepository.FindReanalysisCandidateAsync(context, default));
    }

    [RequiresSqlServerFact]
    public async Task Only_one_concurrent_request_commits_and_list_reads_scalar_eligibility()
    {
        var now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
        var owner = Guid.NewGuid();
        var receipt = Receipt.Upload(ReceiptId.New(), owner, now);
        receipt.Queue(now);
        receipt.BeginProcessing(now);
        receipt.RecordExtraction(new ReceiptReading
        { Total = ExtractedField<Money>.Extracted(Money.From(174, "SEK")) }, now);
        receipt.RecordAnalysisMetadata(0, false, now);
        receipt.CompleteExtraction(now);
        await using (var seed = database.CreateContext())
        {
            seed.Users.Add(new ApplicationUser($"reanalysis-{owner:N}@example.test") { Id = owner });
            seed.Receipts.Add(receipt);
            await seed.SaveChangesAsync();
        }

        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var firstRepository = new SqlReceiptRepository(first);
        var secondRepository = new SqlReceiptRepository(second);
        var list = await firstRepository.ListAsync(owner, null, default, ReceiptListOrder.NewestFirst, 0, 25);
        Assert.True(Assert.Single(list.Items).Reanalysis!.Eligible);
        var sql = SqlReceiptRepository.Page(SqlReceiptRepository.Matching(first, owner, null),
            ReceiptListOrder.NewestFirst, 0, 25, first.Merchants, first.Categories).ToQueryString();
        Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ReceiptItems", sql, StringComparison.Ordinal);
        Assert.Null(await firstRepository.FindAsync(receipt.Id, Guid.NewGuid()));
        var a = (await firstRepository.FindAsync(receipt.Id, owner))!;
        var b = (await secondRepository.FindAsync(receipt.Id, owner))!;
        Assert.True(a.RequestReanalysis(now));
        Assert.True(b.RequestReanalysis(now));
        var results = await Task.WhenAll(new KvittonUnitOfWork(first).TrySaveChangesAsync(),
            new KvittonUnitOfWork(second).TrySaveChangesAsync());
        Assert.Single(results, committed => committed);
        Assert.Single(results, committed => !committed);
        await using var verify = database.CreateContext();
        var persisted = (await new SqlReceiptRepository(verify).FindAsync(receipt.Id, owner))!;
        Assert.Equal(ReceiptStatus.Queued, persisted.Status);
        Assert.Equal(10, persisted.RequestedAnalysisRevision);
        Assert.Equal(174m, persisted.Total!.Value.Amount);
        Assert.False(persisted.Reanalysis.Eligible);
    }

    [RequiresSqlServerFact]
    public async Task Upgrading_legacy_rows_protects_reviews_and_identifies_missing_fields()
    {
        var connection = new SqlConnectionStringBuilder(database.ConnectionString)
        { InitialCatalog = $"Kvitton_Test_Reanalysis_{Guid.NewGuid():N}" }.ConnectionString;
        var now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
        var owner = Guid.NewGuid();
        var untouched = Guid.NewGuid();
        var edited = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        try
        {
            await using var context = SqlServerDatabase.CreateContext(connection);
            var migrations = context.Database.GetMigrations().ToArray();
            await context.GetService<IMigrator>().MigrateAsync(migrations.TakeWhile(name => !name.EndsWith("_SelectiveReceiptReanalysis", StringComparison.Ordinal)).Last());
            // Seed only fields present before the reanalysis and account-security migrations.
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [Users] ([Id], [EmailConfirmed], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
                VALUES ({owner}, 0, 0, 0, 0, 0);
                """);
            foreach (var id in new[] { untouched, edited, unknown })
            {
                var updated = id == edited ? now.AddHours(1) : now;
                await context.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO [Receipts] ([Id], [UserId], [Status], [CreatedAtUtc], [UpdatedAtUtc], [ProcessingAttemptCount])
                    VALUES ({id}, {owner}, 5, {now}, {updated}, 1);
                    """);
                if (id != unknown)
                {
                    await context.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO [ReceiptProcessingAttempts]
                            ([Id], [ReceiptId], [AttemptNumber], [StartedAtUtc], [FinishedAtUtc], [Outcome])
                        VALUES ({Guid.NewGuid()}, {id}, 1, {now}, {now}, 1);
                        """);
                }
            }
            await context.GetService<IMigrator>().MigrateAsync();
            var rows = await new SqlReceiptRepository(context).ListAsync(owner, null, default,
                ReceiptListOrder.NewestFirst, 0, 25);
            Assert.True(Assert.Single(rows.Items, row => row.Id.Value == untouched).Reanalysis!.Eligible);
            Assert.False(Assert.Single(rows.Items, row => row.Id.Value == edited).Reanalysis!.Eligible);
            Assert.False(Assert.Single(rows.Items, row => row.Id.Value == unknown).Reanalysis!.Eligible);
            var missing = Assert.Single(rows.Items, row => row.Id.Value == untouched).Reanalysis!;
            Assert.Equal(new[] { "MissingMerchant", "MissingDate", "MissingTotal" }, missing.Reasons);
            Assert.Equal(now, missing.AnalyzedAtUtc);
        }
        finally
        {
            await SqlServerDatabase.DropAsync(connection);
        }
    }
}
