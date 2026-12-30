using Kvitton.Application.Receipts;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class ReceiptTableDatabaseTests(SqlServerDatabase database)
{
    [RequiresSqlServerFact]
    public async Task Table_sorts_keep_missing_rows_last_and_page_the_complete_owned_result()
    {
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
        await using var context = database.CreateContext();
        foreach (var id in new[] { owner, other })
        {
            context.Users.Add(new ApplicationUser($"table-{id:N}@example.test") { Id = id });
        }

        var merchant = Merchant.FirstSeen(MerchantName.From($"Orient {owner:N}"), now);
        merchant.DescribeAddress("Testgatan 5", "214 44", "Malmo", null);
        context.Merchants.Add(merchant);
        var alternate = Merchant.FirstSeen(MerchantName.From($"Alpha {owner:N}"), now);
        alternate.DescribeAddress("Annangatan 7", "123 45", "Stockholm", null);
        context.Merchants.Add(alternate);
        var receiptIds = new List<ReceiptId>();
        for (var i = 0; i < 34; i++)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), i == 32 ? other : owner, now.AddMinutes(i));
            receipt.Queue(now.AddMinutes(i));
            if (i < 30)
            {
                var shop = i % 2 == 0 ? merchant : alternate;
                receipt.BeginProcessing(now.AddMinutes(i));
                receipt.RecordExtraction(new ReceiptReading
                {
                    Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From(shop.CanonicalName), null),
                    Total = ExtractedField<Money>.Extracted(Money.From(i % 5, i % 2 == 0 ? "SEK" : "EUR"), null),
                    TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 9, 13).AddDays(i % 4), null),
                    TransactionTime = ExtractedField<TimeOnly>.Extracted(new TimeOnly(10, i, 0), null),
                }, now.AddMinutes(i));
                receipt.FileUnder(shop, now.AddMinutes(i));
                receipt.CompleteExtraction(now.AddMinutes(i));
            }
            if (i == 33)
            {
                receipt.Delete(now.AddMinutes(i));
            }

            if (i < 32)
            {
                receiptIds.Add(receipt.Id);
            }

            context.Receipts.Add(receipt);
        }
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var repository = new SqlReceiptRepository(context);
        foreach (var order in Enum.GetValues<ReceiptListOrder>())
        {
            var first = await repository.ListAsync(owner, null, default, order, 0, 25);
            var second = await repository.ListAsync(owner, null, default, order, 25, 25);
            var all = await repository.ListAsync(owner, null, default, order, 0, 100);
            Assert.Equal(32, first.TotalCount);
            Assert.Equal(32, all.Items.Count);
            Assert.Equal(all.Items.Select(r => r.Id), first.Items.Concat(second.Items).Select(r => r.Id));
            Assert.Equal(receiptIds.OrderBy(id => id.Value), all.Items.Select(r => r.Id).OrderBy(id => id.Value));
            Assert.Equal(32, all.Items.Select(r => r.Id).Distinct().Count());
            if (order is not ReceiptListOrder.NewestFirst and not ReceiptListOrder.OldestFirst
                and not ReceiptListOrder.StatusAscending and not ReceiptListOrder.StatusDescending)
            {
                Assert.All(all.Items.TakeLast(2), r => Assert.Null(r.MerchantName));
            }
        }

        var asc = await repository.ListAsync(owner, null, default, ReceiptListOrder.AmountAscending, 0, 100);
        var desc = await repository.ListAsync(owner, null, default, ReceiptListOrder.AmountDescending, 0, 100);
        Assert.Equal(0m, asc.Items[0].TotalAmount);
        Assert.Equal(4m, desc.Items[0].TotalAmount);
        Assert.Contains(asc.Items[0].MerchantAddress, new[] { "Testgatan 5 214 44 Malmo", "Annangatan 7 123 45 Stockholm" });
        Assert.NotNull(asc.Items[0].PurchaseDate);
        Assert.True(asc.Items.Take(30).Select(r => r.TotalAmount).SequenceEqual(asc.Items.Take(30).Select(r => r.TotalAmount).Order()));
        Assert.True(desc.Items.Take(30).Select(r => r.TotalAmount).SequenceEqual(desc.Items.Take(30).Select(r => r.TotalAmount).OrderDescending()));
        var names = await repository.ListAsync(owner, null, default, ReceiptListOrder.MerchantAscending, 0, 100);
        Assert.StartsWith("Alpha", names.Items[0].MerchantName!);
        var reverseNames = await repository.ListAsync(owner, null, default, ReceiptListOrder.MerchantDescending, 0, 100);
        Assert.StartsWith("Orient", reverseNames.Items[0].MerchantName!);
        Assert.Contains(asc.Items, r => r.CurrencyCode == "EUR");
        Assert.Contains(asc.Items, r => r.CurrencyCode == "SEK");

        var queued = await repository.ListAsync(owner, ReceiptStatus.Queued, default, ReceiptListOrder.AddressAscending, 0, 100);
        Assert.Equal(2, queued.TotalCount);
        Assert.All(queued.Items, r => Assert.Null(r.MerchantAddress));

        var editable = await context.Receipts.SingleAsync(r => r.Id == receiptIds[0]);
        editable.UpdateExtractedData(new ReceiptCorrections
        {
            Merchant = MerchantName.From("Corrected shop"),
            Total = 99m,
            CurrencyCode = "SEK",
            TransactionDate = new DateOnly(2026, 9, 14),
            TransactionTime = new TimeOnly(11, 12, 13),
        }, now.AddHours(1));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        var corrected = await repository.ListAsync(owner, null, default, ReceiptListOrder.NewestFirst, 0, 100);
        var changed = Assert.Single(corrected.Items, r => r.Id == receiptIds[0]);
        Assert.Equal("Corrected shop", changed.MerchantName);
        Assert.Equal(99m, changed.TotalAmount);
        Assert.Equal(new DateOnly(2026, 9, 14), changed.PurchaseDate);
        Assert.Equal(new TimeOnly(11, 12, 13), changed.PurchaseTime);
        Assert.Null(changed.MerchantAddress);

        var sql = SqlReceiptRepository.Page(SqlReceiptRepository.Matching(context, owner, null),
            ReceiptListOrder.AmountAscending, 0, 25, context.Merchants, context.Categories).ToQueryString();
        await context.Database.OpenConnectionAsync();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SET SHOWPLAN_XML ON";
        await command.ExecuteNonQueryAsync();
        try
        {
            command.CommandText = sql;
            var plan = (string)(await command.ExecuteScalarAsync())!;
            Assert.Contains("ShowPlanXML", plan, StringComparison.Ordinal);
            Assert.DoesNotContain("ReceiptImages", plan, StringComparison.Ordinal);
        }
        finally
        {
            command.CommandText = "SET SHOWPLAN_XML OFF";
            await command.ExecuteNonQueryAsync();
        }
    }
}
