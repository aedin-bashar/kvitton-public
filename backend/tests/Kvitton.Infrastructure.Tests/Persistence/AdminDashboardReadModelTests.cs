using Kvitton.Application.Admin;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminDashboardReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private const string PeriodKey = "2026-09";

    private readonly SqlServerDatabase _database;

    public AdminDashboardReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task It_counts_accounts_by_verified_locked_and_admin()
    {
        await SeedUserAsync(verified: true).ConfigureAwait(true);
        await SeedUserAsync(verified: false).ConfigureAwait(true);
        await SeedUserAsync(verified: true, lockedUntil: Noon.AddHours(1)).ConfigureAwait(true);
        await SeedAdminAsync().ConfigureAwait(true);

        var data = await ReadAsync().ConfigureAwait(true);

        Assert.True(data.Users.Total >= 4);
        Assert.True(data.Users.Verified >= 3);
        Assert.True(data.Users.LockedOut >= 1);
        Assert.True(data.Users.Admins >= 1);
        Assert.True(data.Users.Verified <= data.Users.Total);
    }

    [RequiresSqlServerFact]
    public async Task It_groups_receipts_by_status()
    {
        var owner = await SeedUserAsync(verified: true).ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview).ConfigureAwait(true);

        var data = await ReadAsync().ConfigureAwait(true);

        var confirmed = data.ReceiptsByStatus.Single(row => row.Status == ReceiptStatus.Confirmed);
        Assert.True(confirmed.Count >= 2);

        Assert.Contains(data.ReceiptsByStatus, row => row.Status == ReceiptStatus.NeedsReview);
    }

    [RequiresSqlServerFact]
    public async Task The_quota_gauge_reads_the_period_row_and_falls_back_when_there_is_none()
    {
        var fallback = await ReadAsync("2027-01").ConfigureAwait(true);
        Assert.Equal(500, fallback.Quota.LimitPages);
        Assert.Equal(0, fallback.Quota.CompletedPages);

        await using (var context = _database.CreateContext())
        {
            Assert.False(
                await context.AnalysisQuotaPeriods
                    .AnyAsync(period => period.PeriodKey == "2027-01")
                    .ConfigureAwait(true));
        }

        await SeedPeriodAsync("2026-11", limit: 500).ConfigureAwait(true);
        var seeded = await ReadAsync("2026-11").ConfigureAwait(true);
        Assert.Equal(500, seeded.Quota.LimitPages);
    }

    [RequiresSqlServerFact]
    public async Task Users_with_a_usage_row_are_counted_and_a_fresh_one_is_not_at_cap()
    {
        var owner = await SeedUserAsync(verified: true).ConfigureAwait(true);

        await SeedUsageAsync(owner, "2026-08").ConfigureAwait(true);

        var data = await ReadAsync("2026-08").ConfigureAwait(true);

        Assert.True(data.Quota.UsersWithUsage >= 1);
        Assert.Equal(0, data.Quota.UsersAtCap);
    }

    [RequiresSqlServerFact]
    public async Task Only_attempts_inside_the_window_come_back()
    {
        var anchor = Noon.AddYears(100);
        var owner = await SeedUserAsync(verified: true).ConfigureAwait(true);
        var receipt = await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview).ConfigureAwait(true);

        await SeedAttemptAsync(receipt, ProcessingAttemptOutcome.Succeeded, anchor.AddDays(-3)).ConfigureAwait(true);
        await SeedAttemptAsync(receipt, ProcessingAttemptOutcome.ProviderError, anchor.AddDays(-3)).ConfigureAwait(true);
        await SeedAttemptAsync(receipt, ProcessingAttemptOutcome.Succeeded, anchor.AddDays(-40)).ConfigureAwait(true);

        var data = await ReadAsync(
                PeriodKey,
                windowStart: anchor.AddDays(-30))
            .ConfigureAwait(true);

        var mine = data.RecentAttempts.Count(a => a.StartedAtUtc >= anchor.AddDays(-4));
        Assert.Equal(2, mine);
        Assert.DoesNotContain(data.RecentAttempts, a => a.StartedAtUtc < anchor.AddDays(-31));
    }

    [RequiresSqlServerFact]
    public async Task It_counts_confirmed_receipts_whose_totals_do_not_add_up()
    {
        var owner = await SeedUserAsync(verified: true).ConfigureAwait(true);

        await SeedConfirmedWithAmountsAsync(owner, subtotal: 80m, tax: 20m, total: 100m).ConfigureAwait(true);
        await SeedConfirmedWithAmountsAsync(owner, subtotal: 80m, tax: 20m, total: 150m).ConfigureAwait(true);
        await SeedConfirmedWithAmountsAsync(owner, subtotal: null, tax: null, total: 100m).ConfigureAwait(true);

        var data = await ReadAsync().ConfigureAwait(true);

        Assert.True(data.DataQuality.ConfirmedReceipts >= 3);
        Assert.True(data.DataQuality.InconsistentTotals >= 1);
    }

    [RequiresSqlServerFact]
    public async Task It_counts_confirmed_receipts_a_person_has_corrected()
    {
        var owner = await SeedUserAsync(verified: true).ConfigureAwait(true);

        await SeedConfirmedWithAmountsAsync(owner, 80m, 20m, 100m, correctTotalTo: 105m).ConfigureAwait(true);
        await SeedConfirmedWithAmountsAsync(owner, 80m, 20m, 100m).ConfigureAwait(true);

        var data = await ReadAsync().ConfigureAwait(true);

        Assert.True(data.DataQuality.CorrectedReceipts >= 1);
    }

    [RequiresSqlServerFact]
    public async Task No_read_takes_a_blob_or_line_item_column()
    {
        await using var context = _database.CreateContext();

        var confirmed = SqlAdminDashboardReadModel.ConfirmedReceipts(context).ToQueryString();
        var byStatus = SqlAdminDashboardReadModel.ReceiptStatusCounts(context).ToQueryString();

        foreach (var sql in new[] { confirmed, byStatus })
        {
            Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("Thumbnail", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("ReceiptItems", sql, StringComparison.Ordinal);
        }

        Assert.Contains("GROUP BY", byStatus, StringComparison.Ordinal);
    }

    private async Task<AdminDashboardData> ReadAsync(
        string periodKey = PeriodKey,
        DateTimeOffset? windowStart = null)
    {
        await using var context = _database.CreateContext();

        var readModel = new SqlAdminDashboardReadModel(
            context,
            Options.Create(new ReceiptAnalysisQuotaOptions()));

        return await readModel
            .ReadAsync(new AdminDashboardCriteria(
                periodKey,
                Noon,
                windowStart ?? Noon.AddDays(-30)))
            .ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync(bool verified, DateTimeOffset? lockedUntil = null)
    {
        var id = Guid.NewGuid();
        var address = $"admin-dashboard-{id:N}@kvitton.test";

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(address)
        {
            Id = id,
            Email = address,
            NormalizedUserName = address.ToUpperInvariant(),
            NormalizedEmail = address.ToUpperInvariant(),
            EmailConfirmed = verified,
            LockoutEnd = lockedUntil,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }

    private async Task SeedAdminAsync()
    {
        var userId = await SeedUserAsync(verified: true).ConfigureAwait(true);

        await using var context = _database.CreateContext();

        var role = await context.Roles
            .FirstOrDefaultAsync(candidate => candidate.Name == "Admin")
            .ConfigureAwait(true);

        if (role is null)
        {
            role = new ApplicationRole
            {
                Id = Guid.NewGuid(),
                Name = "Admin",
                NormalizedName = "ADMIN",
            };

            context.Roles.Add(role);
            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        context.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>
        {
            UserId = userId,
            RoleId = role.Id,
        });

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task SeedPeriodAsync(string periodKey, int limit)
    {
        await using var context = _database.CreateContext();

        context.AnalysisQuotaPeriods.Add(
            AnalysisQuotaPeriod.Open(Guid.NewGuid(), periodKey, limit, Noon));

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task SeedUsageAsync(Guid userId, string periodKey)
    {
        await using var context = _database.CreateContext();

        context.UserQuotaUsages.Add(
            UserQuotaUsage.Open(Guid.NewGuid(), userId, periodKey, Noon));

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task SeedAttemptAsync(
        ReceiptId receiptId,
        ProcessingAttemptOutcome outcome,
        DateTimeOffset startedAt)
    {
        await using var context = _database.CreateContext();

        context.Set<ReceiptProcessingAttempt>().Add(new ReceiptProcessingAttempt
        {
            Id = Guid.NewGuid(),
            ReceiptId = receiptId,
            AttemptNumber = 1,
            StartedAtUtc = startedAt,
            FinishedAtUtc = startedAt.AddSeconds(3),
            DurationMs = 3000,
            Outcome = outcome,
        });

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task<ReceiptId> SeedReceiptAsync(Guid userId, ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From("ICA Maxi"), 0.97m, "ICA Maxi"),
                TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 9, 10), 0.98m),
            },
            Noon.AddSeconds(3));

        if (status is not ReceiptStatus.Processing)
        {
            receipt.CompleteExtraction(Noon.AddSeconds(4));
        }

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(Noon.AddSeconds(5));
        }

        await using var context = _database.CreateContext();
        context.Receipts.Add(receipt);
        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task SeedConfirmedWithAmountsAsync(
        Guid userId,
        decimal? subtotal,
        decimal? tax,
        decimal total,
        decimal? correctTotalTo = null)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From("ICA Maxi"), 0.97m, "ICA Maxi"),
                TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 9, 10), 0.98m),
                Subtotal = subtotal is { } sub
                    ? ExtractedField<Money>.Extracted(Money.From(sub, "SEK"), 0.9m)
                    : null,
                TotalTax = tax is { } vat
                    ? ExtractedField<Money>.Extracted(Money.From(vat, "SEK"), 0.9m)
                    : null,
                Total = ExtractedField<Money>.Extracted(Money.From(total, "SEK"), 0.9m),
            },
            Noon.AddSeconds(3));

        receipt.CompleteExtraction(Noon.AddSeconds(4));

        if (correctTotalTo is { } corrected)
        {
            receipt.UpdateExtractedData(
                new ReceiptCorrections
                {
                    CurrencyCode = "SEK",
                    Subtotal = subtotal,
                    TotalTax = tax,
                    Total = corrected,
                },
                Noon.AddSeconds(5));
        }

        receipt.Confirm(Noon.AddSeconds(6));

        await using var context = _database.CreateContext();
        context.Receipts.Add(receipt);
        await context.SaveChangesAsync().ConfigureAwait(true);
    }
}
