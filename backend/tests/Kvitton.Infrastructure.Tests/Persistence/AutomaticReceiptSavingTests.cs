using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class AutomaticReceiptSavingTests(SqlServerDatabase database)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Purchase = new(2026, 7, 25);

    [RequiresSqlServerFact]
    public async Task Saved_readings_are_reportable_without_fabricating_review_and_optional_edits_update_them()
    {
        var owner = Guid.NewGuid();
        var stranger = Guid.NewGuid();
        var saved = Extract(owner, Purchase, 74m);
        var missingTotal = Extract(owner, Purchase, null);
        var missingDate = Extract(owner, null, 90m);
        var zero = Extract(owner, Purchase, 0m);
        var foreign = Extract(stranger, Purchase, 999m);
        await using (var write = database.CreateContext())
        {
            write.Users.Add(new ApplicationUser($"auto-{owner:N}@example.test") { Id = owner });
            write.Users.Add(new ApplicationUser($"auto-{stranger:N}@example.test") { Id = stranger });
            write.Receipts.AddRange(saved, missingTotal, missingDate, zero, foreign);
            await write.SaveChangesAsync();
        }

        await using var context = database.CreateContext();
        var reports = new SqlSpendingInsightsReadModel(context);
        var rows = await reports.ReadAsync(owner, Purchase, Purchase);
        Assert.Equal(2, rows.Count);
        Assert.Equal(74m, rows.Sum(row => row.Total));
        Assert.DoesNotContain(rows, row => row.ReceiptId == foreign.Id);
        Assert.Empty(await reports.ReadAsync(owner, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));
        var receipt = await context.Receipts.SingleAsync(row => row.Id == saved.Id);
        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
        Assert.Null(receipt.ConfirmedAtUtc);
        Assert.False(receipt.AnalysisProtectedByUser);
        Assert.Contains("LowConfidence", receipt.Reanalysis.Reasons);

        receipt.UpdateExtractedData(new ReceiptCorrections
        {
            Merchant = MerchantName.From("Corrected shop"),
            TransactionDate = Purchase,
            CurrencyCode = "SEK",
            Total = 80m,
        }, Now.AddMinutes(1));
        await context.SaveChangesAsync();
        Assert.Equal(80m, (await reports.ReadAsync(owner, Purchase, Purchase)).Sum(row => row.Total));
        Assert.Null(receipt.ConfirmedAtUtc);
        Assert.True(receipt.AnalysisProtectedByUser);
        Assert.Empty(receipt.Reanalysis.Reasons);

        receipt.Confirm(Now.AddMinutes(2));
        receipt.Reopen(Now.AddMinutes(3));
        await context.SaveChangesAsync();
        Assert.Equal(80m, (await reports.ReadAsync(owner, Purchase, Purchase)).Sum(row => row.Total));
        receipt.Delete(Now.AddMinutes(4));
        await context.SaveChangesAsync();
        Assert.Equal(0m, Assert.Single(await reports.ReadAsync(owner, Purchase, Purchase)).Total);
    }

    [RequiresSqlServerFact]
    public async Task Legacy_deadlines_without_evidence_are_excluded_from_lists_and_reminders()
    {
        var owner = Guid.NewGuid();
        var receipt = Extract(owner, Purchase, 74m);
        await using var context = database.CreateContext();
        context.Users.Add(new ApplicationUser($"auto-legacy-{owner:N}@example.test") { Id = owner });
        context.Receipts.Add(receipt);
        await context.SaveChangesAsync();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE Receipts SET ReturnDeadlineDate = {Purchase.AddDays(30)} WHERE Id = {receipt.Id.Value} AND UserId = {owner}");
        Assert.Empty(await new SqlOpenReturnsReadModel(context).ReadOpenAsync(owner, Purchase));
        var reminders = await new SqlExpiryReminderReadModel(context).ReadDueAsync(Purchase.AddDays(28), 30, 7);
        Assert.DoesNotContain(reminders.ReturnWindows, row => row.UserId == owner);
        Assert.Empty(await new SqlOpenReturnsReadModel(context).ReadOpenAsync(Guid.NewGuid(), Purchase));
        var sql = SqlSpendingInsightsReadModel.CountedReceipts(context, owner, Purchase, Purchase).ToQueryString();
        Assert.DoesNotContain("ReceiptImages", sql);
        Assert.DoesNotContain("ReceiptItems", sql);
    }

    private static Receipt Extract(Guid owner, DateOnly? date, decimal? total)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), owner, Now);
        receipt.Queue(Now);
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        {
            Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("Machine shop"), 0.5m),
            TransactionDate = date is { } day ? ExtractedField<DateOnly>.Extracted(day) : null,
            Total = total is { } amount ? ExtractedField<Money>.Extracted(Money.From(amount, "SEK")) : null,
        }, Now);
        receipt.RecordAnalysisMetadata(2, false, Now);
        receipt.CompleteExtraction(Now);
        return receipt;
    }
}
