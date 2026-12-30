using Kvitton.Application.Reminders;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class ExpiryReminderReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 6, 1);

    private readonly SqlServerDatabase _database;

    public ExpiryReminderReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_warranty_inside_the_lead_time_with_no_reminder_comes_back_with_its_owner()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var id = await SeedWarrantyAsync(owner, new DateOnly(2026, 6, 20)).ConfigureAwait(true);

        var candidates = await ReadAsync().ConfigureAwait(true);

        var warranty = Assert.Single(candidates.Warranties, w => w.UserId == owner);
        Assert.Equal(id, warranty.Id);
        Assert.Equal(owner, warranty.UserId);
        Assert.Equal(new DateOnly(2026, 6, 20), warranty.ExpiresOn);
    }

    [RequiresSqlServerFact]
    public async Task A_warranty_already_reminded_or_out_of_range_is_left_out()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedWarrantyAsync(owner, new DateOnly(2026, 6, 10), reminded: true).ConfigureAwait(true);
        await SeedWarrantyAsync(owner, new DateOnly(2026, 8, 1)).ConfigureAwait(true);
        await SeedWarrantyAsync(owner, new DateOnly(2026, 5, 20)).ConfigureAwait(true);

        var candidates = await ReadAsync().ConfigureAwait(true);

        Assert.DoesNotContain(candidates.Warranties, w => w.UserId == owner);
    }

    [RequiresSqlServerFact]
    public async Task Warranties_come_back_across_every_account()
    {
        var one = await SeedUserAsync().ConfigureAwait(true);
        var two = await SeedUserAsync().ConfigureAwait(true);

        await SeedWarrantyAsync(one, new DateOnly(2026, 6, 15)).ConfigureAwait(true);
        await SeedWarrantyAsync(two, new DateOnly(2026, 6, 18)).ConfigureAwait(true);

        var candidates = await ReadAsync().ConfigureAwait(true);

        var mine = candidates.Warranties.Where(w => w.UserId == one || w.UserId == two).ToList();
        Assert.Equal(2, mine.Count);
        Assert.Equal([one, two], mine.Select(w => w.UserId));
    }

    [RequiresSqlServerFact]
    public async Task A_confirmed_receipt_whose_return_window_is_closing_comes_back_with_its_shop()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 5, 7)).ConfigureAwait(true);

        var candidates = await ReadAsync().ConfigureAwait(true);

        var window = Assert.Single(candidates.ReturnWindows, w => w.UserId == owner);
        Assert.Equal(owner, window.UserId);
        Assert.Equal("Stadium", window.MerchantName);
        Assert.Equal(new DateOnly(2026, 6, 6), window.ReturnDeadline);
    }

    [RequiresSqlServerFact]
    public async Task Saved_receipts_have_closing_return_windows_without_explicit_review()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 5, 7)).ConfigureAwait(true);

        var candidates = await ReadAsync().ConfigureAwait(true);

        Assert.Contains(candidates.ReturnWindows, w => w.UserId == owner);
    }

    private async Task<ExpiryReminderCandidates> ReadAsync()
    {
        await using var context = _database.CreateContext();

        return await new SqlExpiryReminderReadModel(context)
            .ReadDueAsync(Today, WarrantyTracking.ReminderLeadDays, Receipt.ReturnReminderLeadDays)
            .ConfigureAwait(true);
    }

    private async Task<WarrantyTrackingId> SeedWarrantyAsync(
        Guid userId,
        DateOnly expiresOn,
        bool reminded = false)
    {
        var purchaseDate = expiresOn.AddMonths(-12);

        var warranty = WarrantyTracking.Create(
            WarrantyTrackingId.New(), userId, await SeedReceiptAsync(userId, ReceiptStatus.Confirmed, purchaseDate).ConfigureAwait(true),
            null, "Kaffebryggare", 12, purchaseDate, null);

        if (reminded)
        {
            warranty.MarkReminderSent(Noon);
        }

        await using var context = _database.CreateContext();

        context.WarrantyTrackings.Add(warranty);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return warranty.Id;
    }

    private async Task<ReceiptId> SeedReceiptAsync(Guid userId, ReceiptStatus status, DateOnly date)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("Stadium"), 0.97m, "Stadium"),
                ReturnWindowDays = 30,
                TransactionDate = ExtractedField<DateOnly>.Extracted(date, 0.98m),
                Total = ExtractedField<Money>.Extracted(Money.From(899.00m, "SEK"), 0.98m),
            },
            Noon.AddSeconds(3));
        receipt.CompleteExtraction(Noon.AddSeconds(5));

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(Noon.AddSeconds(6));
        }

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"reminder-{id:N}@kvitton.test";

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
