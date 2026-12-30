using Kvitton.Application.Admin;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminQuotaReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AdminQuotaReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_period_with_no_row_falls_back_to_the_configured_limit()
    {
        var periodKey = UniquePeriodKey();

        var data = await ReadAsync(periodKey).ConfigureAwait(true);

        Assert.Equal(500, data.Global.LimitPages);
        Assert.Equal(0, data.Global.CompletedPages);
        Assert.Empty(data.Users);
    }

    [RequiresSqlServerFact]
    public async Task The_global_gauge_reads_the_period_row()
    {
        var periodKey = UniquePeriodKey();
        await SeedPeriodAsync(periodKey, completed: 327, reserved: 1).ConfigureAwait(true);

        var data = await ReadAsync(periodKey).ConfigureAwait(true);

        Assert.Equal(327, data.Global.CompletedPages);
        Assert.Equal(1, data.Global.ReservedPages);
    }

    [RequiresSqlServerFact]
    public async Task Only_accounts_with_a_usage_row_appear_and_the_heaviest_comes_first()
    {
        var periodKey = UniquePeriodKey();
        var light = await SeedUserAsync($"light-{periodKey}@kvitton.test").ConfigureAwait(true);
        var heavy = await SeedUserAsync($"heavy-{periodKey}@kvitton.test").ConfigureAwait(true);
        await SeedUserAsync($"untouched-{periodKey}@kvitton.test").ConfigureAwait(true);

        await SeedUsageAsync(light, periodKey, used: 2).ConfigureAwait(true);
        await SeedUsageAsync(heavy, periodKey, used: 9, capOverride: 40, bonus: 5).ConfigureAwait(true);

        var data = await ReadAsync(periodKey).ConfigureAwait(true);

        Assert.Equal(2, data.Users.Count);
        Assert.Equal(heavy, data.Users[0].UserId);
        Assert.Equal(9, data.Users[0].PagesUsed);
        Assert.Equal(40, data.Users[0].CapOverride);
        Assert.Equal(5, data.Users[0].BonusPages);
        Assert.Equal(45, data.Users[0].EffectiveCap);
        Assert.Equal(light, data.Users[1].UserId);
    }

    [RequiresSqlServerFact]
    public async Task A_users_waiting_count_is_its_own_waiting_receipts_and_nobody_elses()
    {
        var periodKey = UniquePeriodKey();
        var user = await SeedUserAsync($"waiter-{periodKey}@kvitton.test").ConfigureAwait(true);
        var other = await SeedUserAsync($"other-{periodKey}@kvitton.test").ConfigureAwait(true);

        await SeedUsageAsync(user, periodKey, used: 1).ConfigureAwait(true);
        await SeedWaitingReceiptAsync(user, ReceiptWaitingReason.UserMonthlyCapReached).ConfigureAwait(true);
        await SeedWaitingReceiptAsync(user, ReceiptWaitingReason.UserMonthlyCapReached).ConfigureAwait(true);
        await SeedWaitingReceiptAsync(other, ReceiptWaitingReason.MonthlyFreeQuotaExhausted).ConfigureAwait(true);

        var data = await ReadAsync(periodKey).ConfigureAwait(true);

        var row = Assert.Single(data.Users);
        Assert.Equal(user, row.UserId);
        Assert.Equal(2, row.WaitingCount);
    }

    [RequiresSqlServerFact]
    public async Task The_waiting_queue_is_every_account_oldest_wait_first()
    {
        var tag = Tag();
        var first = await SeedUserAsync($"first-{tag}@kvitton.test").ConfigureAwait(true);
        var second = await SeedUserAsync($"second-{tag}@kvitton.test").ConfigureAwait(true);

        var older = await SeedWaitingReceiptAsync(
                second,
                ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                waitingSince: Noon.AddDays(-5))
            .ConfigureAwait(true);
        var newer = await SeedWaitingReceiptAsync(
                first,
                ReceiptWaitingReason.UserMonthlyCapReached,
                waitingSince: Noon.AddDays(-1))
            .ConfigureAwait(true);

        var data = await ReadAsync(UniquePeriodKey()).ConfigureAwait(true);

        var queue = data.WaitingQueue
            .Where(row => row.ReceiptId == older || row.ReceiptId == newer)
            .ToArray();

        Assert.Equal(2, queue.Length);
        Assert.Equal(older, queue[0].ReceiptId);
        Assert.Equal(second, queue[0].UserId);
        Assert.Equal(newer, queue[1].ReceiptId);
    }

    private static string Tag() => Guid.NewGuid().ToString("N")[..12];

    private static string UniquePeriodKey()
    {
        var bytes = Guid.NewGuid().ToByteArray();
        var year = 2100 + ((bytes[0] << 8 | bytes[1]) % 900);
        var month = 1 + (bytes[2] % 12);

        return $"{year:D4}-{month:D2}";
    }

    private async Task<AdminQuotaData> ReadAsync(string periodKey)
    {
        await using var context = _database.CreateContext();

        return await new SqlAdminQuotaReadModel(context, Options.Create(new ReceiptAnalysisQuotaOptions()))
            .ReadAsync(new AdminQuotaReadCriteria(periodKey, Noon))
            .ConfigureAwait(true);
    }

    private async Task SeedPeriodAsync(string periodKey, int completed, int reserved)
    {
        var period = AnalysisQuotaPeriod.Open(Guid.NewGuid(), periodKey, 500, Noon);

        if (completed > 0)
        {
            period.TryReserve(completed, Noon);
            period.CompleteReservation(completed, Noon);
        }

        if (reserved > 0)
        {
            period.TryReserve(reserved, Noon);
        }

        await using var context = _database.CreateContext();
        context.AnalysisQuotaPeriods.Add(period);
        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync(string email)
    {
        var id = Guid.NewGuid();

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(email)
        {
            Id = id,
            Email = email,
            NormalizedUserName = email.ToUpperInvariant(),
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }

    private async Task SeedUsageAsync(
        Guid userId,
        string periodKey,
        int used,
        int? capOverride = null,
        int bonus = 0)
    {
        var usage = UserQuotaUsage.Open(Guid.NewGuid(), userId, periodKey, Noon);

        if (capOverride is { } cap)
        {
            usage.OverrideCap(cap, Noon);
        }

        if (bonus > 0)
        {
            usage.GrantBonusPages(bonus, Noon);
        }

        if (used > 0)
        {
            usage.TryReserve(used, 500, Noon);
            usage.CompleteReservation(used, Noon);
        }

        await using var context = _database.CreateContext();
        context.UserQuotaUsages.Add(usage);
        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task<ReceiptId> SeedWaitingReceiptAsync(
        Guid userId,
        ReceiptWaitingReason reason,
        DateTimeOffset? waitingSince = null)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, waitingSince ?? Noon);

        receipt.Queue((waitingSince ?? Noon).AddSeconds(1));
        receipt.WaitForQuota(reason, waitingSince ?? Noon, (waitingSince ?? Noon).AddDays(7));

        await using var context = _database.CreateContext();
        context.Receipts.Add(receipt);
        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }
}
