using Kvitton.Application.Insights;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class SpendingInsightsReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public SpendingInsightsReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task It_answers_the_caller_s_confirmed_receipts_inside_the_range()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var inside = await SeedReceiptAsync(
            owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 250.50m).ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 6, 30), 99m)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 1), 99m)
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        var row = Assert.Single(rows);

        Assert.Equal(inside, row.ReceiptId);
        Assert.Equal(new DateOnly(2026, 7, 9), row.Date);
        Assert.Equal(250.50m, row.Total);
        Assert.Equal("SEK", row.CurrencyCode);
    }

    [RequiresSqlServerFact]
    public async Task The_first_and_last_day_of_the_range_are_both_inside_it()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 1), 10m)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 31), 20m)
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Equal(2, rows.Count);
    }

    [RequiresSqlServerFact]
    public async Task Saved_receipts_count_without_confirmation_but_processing_readings_do_not()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 7, 9), 500m)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Processing, new DateOnly(2026, 7, 10), 500m)
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Equal(500m, Assert.Single(rows).Total);
    }

    [RequiresSqlServerFact]
    public async Task Somebody_else_s_receipts_are_in_no_period_of_mine()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 500m)
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Empty(rows);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_transaction_date_is_in_no_period()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, date: null, 500m).ConfigureAwait(true);

        var rows = await ReadAsync(owner, DateOnly.MinValue, DateOnly.MaxValue).ConfigureAwait(true);

        Assert.Empty(rows);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_total_is_not_a_zero_spending_entry()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), total: null)
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Empty(rows);
    }

    [RequiresSqlServerFact]
    public async Task The_purchase_time_a_receipt_carries_comes_back_on_the_row()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(
                owner,
                ReceiptStatus.Confirmed,
                new DateOnly(2026, 7, 9),
                250.50m,
                time: new TimeOnly(17, 30))
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Equal(new TimeOnly(17, 30), Assert.Single(rows).Time);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_purchase_time_comes_back_with_no_time()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 99m)
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Null(Assert.Single(rows).Time);
    }

    [RequiresSqlServerFact]
    public async Task The_read_takes_no_blob_column()
    {
        await using var context = _database.CreateContext();

        var sql = SqlSpendingInsightsReadModel
            .CountedReceipts(context, Guid.NewGuid(), new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ToQueryString();

        Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("Thumbnail", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ReceiptItems", sql, StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task Report_dates_cover_only_the_owners_counted_purchases()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);
        var first = new DateOnly(2025, 7, 2);
        var last = new DateOnly(2026, 12, 23);
        await using var context = _database.CreateContext();
        var reader = new SqlSpendingInsightsReadModel(context);

        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, first.AddDays(-1), 50m).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, last.AddDays(1), null).ConfigureAwait(true);
        Assert.Null(await reader.ReadPeriodAsync(owner, CancellationToken.None).ConfigureAwait(true));

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, first, 549m).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, last, 77m).ConfigureAwait(true);
        Assert.Equal(
            new SpendingPeriod(first, last),
            await reader.ReadPeriodAsync(owner, CancellationToken.None).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task The_earliest_date_is_the_first_confirmed_purchase_the_caller_has()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 250m)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2025, 11, 3), 40m)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 1, 20), 90m)
            .ConfigureAwait(true);

        Assert.Equal(new DateOnly(2025, 11, 3), await EarliestAsync(owner).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task The_earliest_date_includes_saved_receipts_without_review_and_preserves_owner_scope()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2020, 1, 1), 40m)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, date: null, 40m).ConfigureAwait(true);
        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2019, 1, 1), 40m)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 1, 20), 90m)
            .ConfigureAwait(true);

        Assert.Equal(new DateOnly(2020, 1, 1), await EarliestAsync(owner).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task An_account_with_no_confirmed_receipts_has_no_earliest_date()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        Assert.Null(await EarliestAsync(owner).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task The_category_a_receipt_was_filed_under_comes_back_on_the_row()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(
                owner,
                ReceiptStatus.Confirmed,
                new DateOnly(2026, 7, 9),
                250.50m,
                Category.FallbackId)
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Equal(Category.FallbackId, Assert.Single(rows).CategoryId);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_that_was_never_categorised_comes_back_with_no_category()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 99m)
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Null(Assert.Single(rows).CategoryId);
    }

    [RequiresSqlServerFact]
    public async Task The_shop_a_receipt_is_from_comes_back_on_the_row()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync().ConfigureAwait(true);

        await SeedReceiptAsync(
                owner,
                ReceiptStatus.Confirmed,
                new DateOnly(2026, 7, 9),
                250.50m,
                shop: shop)
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Equal(shop.Id, Assert.Single(rows).MerchantId);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_whose_merchant_was_never_resolved_comes_back_with_no_shop()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 99m)
            .ConfigureAwait(true);

        var rows = await ReadAsync(owner, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))
            .ConfigureAwait(true);

        Assert.Null(Assert.Single(rows).MerchantId);
    }

    [RequiresSqlServerFact]
    public async Task The_first_visit_is_the_earliest_confirmed_purchase_at_each_shop()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var first = await SeedMerchantAsync().ConfigureAwait(true);
        var second = await SeedMerchantAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 10m, shop: first)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2025, 11, 3), 10m, shop: first)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 2, 1), 10m, shop: second)
            .ConfigureAwait(true);

        var visits = await FirstVisitsAsync(owner).ConfigureAwait(true);

        Assert.Equal(2, visits.Count);
        Assert.Equal(
            new DateOnly(2025, 11, 3),
            Assert.Single(visits, visit => visit.MerchantId == first.Id).FirstVisit);
        Assert.Equal(
            new DateOnly(2026, 2, 1),
            Assert.Single(visits, visit => visit.MerchantId == second.Id).FirstVisit);
    }

    [RequiresSqlServerFact]
    public async Task The_first_visits_ignore_what_no_period_would_have_counted_and_receipts_with_no_shop()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2020, 1, 1), 10m, shop: shop)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, date: null, 10m, shop: shop)
            .ConfigureAwait(true);
        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2019, 1, 1), 10m, shop: shop)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 1, 20), 10m)
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 3, 4), 10m, shop: shop)
            .ConfigureAwait(true);

        var visit = Assert.Single(await FirstVisitsAsync(owner).ConfigureAwait(true));

        Assert.Equal(shop.Id, visit.MerchantId);
        Assert.Equal(new DateOnly(2020, 1, 1), visit.FirstVisit);
    }

    [RequiresSqlServerFact]
    public async Task An_account_with_no_confirmed_receipts_has_no_first_visits()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        Assert.Empty(await FirstVisitsAsync(owner).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task The_first_visit_read_takes_no_blob_column()
    {
        await using var context = _database.CreateContext();

        var sql = SqlSpendingInsightsReadModel
            .MerchantFirstVisits(context, Guid.NewGuid())
            .ToQueryString();

        Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("Thumbnail", sql, StringComparison.Ordinal);

        Assert.Contains("MIN(", sql, StringComparison.Ordinal);
        Assert.Contains("GROUP BY", sql, StringComparison.Ordinal);
    }

    private async Task<IReadOnlyList<MerchantFirstVisit>> FirstVisitsAsync(Guid userId)
    {
        await using var context = _database.CreateContext();

        return await new SqlSpendingInsightsReadModel(context)
            .ReadMerchantFirstVisitsAsync(userId)
            .ConfigureAwait(true);
    }

    private async Task<Merchant> SeedMerchantAsync()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From($"Butik {Guid.NewGuid():N}"), Noon);

        await using var context = _database.CreateContext();

        context.Merchants.Add(merchant);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return merchant;
    }

    private async Task<DateOnly?> EarliestAsync(Guid userId)
    {
        await using var context = _database.CreateContext();

        return await new SqlSpendingInsightsReadModel(context)
            .ReadEarliestDateAsync(userId)
            .ConfigureAwait(true);
    }

    private async Task<IReadOnlyList<SpendingReceiptRow>> ReadAsync(
        Guid userId,
        DateOnly from,
        DateOnly to)
    {
        await using var context = _database.CreateContext();

        return await new SqlSpendingInsightsReadModel(context)
            .ReadAsync(userId, from, to)
            .ConfigureAwait(true);
    }

    private async Task<ReceiptId> SeedReceiptAsync(
        Guid userId,
        ReceiptStatus status,
        DateOnly? date,
        decimal? total,
        CategoryId? category = null,
        Merchant? shop = null,
        TimeOnly? time = null)
    {
        var merchantName = shop?.CanonicalName ?? "ICA Maxi Lindhagen";
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From(merchantName),
                    0.97m,
                    merchantName),
                TransactionDate = date is { } day
                    ? ExtractedField<DateOnly>.Extracted(day, 0.98m)
                    : null,
                TransactionTime = time is { } clock
                    ? ExtractedField<TimeOnly>.Extracted(clock, 0.98m)
                    : null,
                Total = total is { } amount
                    ? ExtractedField<Money>.Extracted(Money.From(amount, "SEK"), 0.98m)
                    : null,
            },
            Noon.AddSeconds(3));

        if (category is { } filedUnder)
        {
            receipt.Categorize([], [], filedUnder, Noon.AddSeconds(4));
        }

        await using var context = _database.CreateContext();

        if (shop is not null)
        {
            receipt.FileUnder(
                await context.Merchants.SingleAsync(m => m.Id == shop.Id).ConfigureAwait(true),
                Noon.AddSeconds(4));
        }

        if (status is not ReceiptStatus.Processing)
        {
            receipt.CompleteExtraction(Noon.AddSeconds(5));
        }

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(Noon.AddSeconds(6));
        }

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"spending-insights-{id:N}@kvitton.test";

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
