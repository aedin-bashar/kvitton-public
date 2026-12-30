using Kvitton.Application.Returns;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class OpenReturnsReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly AsOf = new(2026, 8, 20);

    private readonly SqlServerDatabase _database;

    public OpenReturnsReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_confirmed_receipt_still_in_its_window_comes_back_with_its_shop_date_and_total()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var id = await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 5))
            .ConfigureAwait(true);

        var row = Assert.Single(await ReadAsync(owner).ConfigureAwait(true));

        Assert.Equal(id, row.ReceiptId);
        Assert.Equal("Stadium", row.MerchantName);
        Assert.Equal(new DateOnly(2026, 8, 5), row.PurchaseDate);
        Assert.Equal(new DateOnly(2026, 9, 4), row.ReturnDeadline);
        Assert.Equal(899.00m, row.TotalAmount);
        Assert.Equal("SEK", row.CurrencyCode);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_whose_window_has_closed_is_left_out_and_the_last_day_is_still_in()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var lastDay = await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 21))
            .ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 20))
            .ConfigureAwait(true);

        var row = Assert.Single(await ReadAsync(owner).ConfigureAwait(true));

        Assert.Equal(lastDay, row.ReceiptId);
        Assert.Equal(AsOf, row.ReturnDeadline);
    }

    [RequiresSqlServerFact]
    public async Task Saved_receipts_have_return_windows_without_review_and_respect_owner_scope()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 8, 10))
            .ConfigureAwait(true);
        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 10))
            .ConfigureAwait(true);

        Assert.Single(await ReadAsync(owner).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_confirmed_receipt_with_no_purchase_date_has_no_deadline_and_is_left_out()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, date: null).ConfigureAwait(true);

        Assert.Empty(await ReadAsync(owner).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task Optional_editing_does_not_hide_a_return_window()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 8, 5), reopened: true)
            .ConfigureAwait(true);

        Assert.Single(await ReadAsync(owner).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task The_rows_come_back_soonest_deadline_first()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 12), merchant: "Later")
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 1), merchant: "Sooner")
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner).ConfigureAwait(true);

        Assert.Equal(["Sooner", "Later"], rows.Select(row => row.MerchantName ?? string.Empty));
    }

    [RequiresSqlServerFact]
    public async Task The_read_takes_no_blob_column()
    {
        await using var context = _database.CreateContext();

        var sql = SqlOpenReturnsReadModel
            .OpenReturns(context, Guid.NewGuid(), AsOf)
            .ToQueryString();

        Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("Thumbnail", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ReceiptItems", sql, StringComparison.Ordinal);
    }

    private async Task<IReadOnlyList<OpenReturnRow>> ReadAsync(Guid userId)
    {
        await using var context = _database.CreateContext();

        return await new SqlOpenReturnsReadModel(context)
            .ReadOpenAsync(userId, AsOf)
            .ConfigureAwait(true);
    }

    private async Task<ReceiptId> SeedReceiptAsync(
        Guid userId,
        ReceiptStatus status,
        DateOnly? date,
        string merchant = "Stadium",
        bool reopened = false)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From(merchant),
                    0.97m,
                    merchant),
                ReturnWindowDays = 30,
                TransactionDate = date is { } day
                    ? ExtractedField<DateOnly>.Extracted(day, 0.98m)
                    : null,
                Total = ExtractedField<Money>.Extracted(Money.From(899.00m, "SEK"), 0.98m),
            },
            Noon.AddSeconds(3));

        receipt.CompleteExtraction(Noon.AddSeconds(5));

        if (status is ReceiptStatus.Confirmed || reopened)
        {
            receipt.Confirm(Noon.AddSeconds(6));
        }

        if (reopened)
        {
            receipt.Reopen(Noon.AddSeconds(7));
        }

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"open-returns-{id:N}@kvitton.test";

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
