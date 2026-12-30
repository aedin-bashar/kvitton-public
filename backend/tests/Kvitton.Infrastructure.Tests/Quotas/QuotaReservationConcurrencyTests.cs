using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Quotas;

[Collection(SqlServerCollection.Name)]
public class QuotaReservationConcurrencyTests
{
    private const int Racers = 12;

    private readonly SqlServerDatabase _database;

    public QuotaReservationConcurrencyTests(SqlServerDatabase database)
    {
        _database = database;
    }

    [RequiresSqlServerFact]
    public async Task Exactly_one_of_twelve_parallel_callers_takes_the_last_page_of_the_month()
    {
        const string PeriodKey = "2026-01";
        const int Limit = 4;

        var now = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
        var user = await SeedUserAsync().ConfigureAwait(true);

        await TakeSequentiallyAsync(user, count: 3, Limit, userCap: 500, now).ConfigureAwait(true);

        var receipts = await SeedReceiptsAsync(user, Racers, now).ConfigureAwait(true);
        var results = await RaceAsync(receipts, user, Limit, userCap: 500, now).ConfigureAwait(true);

        Assert.Equal(1, results.Count(r => r.Outcome is QuotaReservationOutcome.Reserved));

        Assert.DoesNotContain(results, r => r.Outcome is QuotaReservationOutcome.UserCapReached);

        var (period, usage, reservations) = await ReadLedgerAsync(PeriodKey, user).ConfigureAwait(true);

        Assert.Equal(Limit, period.ReservedPages);
        Assert.Equal(0, period.CompletedPages);
        Assert.Equal(0, period.AvailablePages);
        Assert.Equal(Limit, usage.PagesReserved);
        Assert.Equal(Limit, reservations);

        var latecomer = await ReserveOnceAsync(user, Limit, userCap: 500, now).ConfigureAwait(true);

        Assert.Equal(QuotaReservationOutcome.GlobalQuotaExhausted, latecomer.Outcome);
    }

    [RequiresSqlServerFact]
    public async Task Exactly_one_of_twelve_parallel_callers_takes_the_last_page_of_the_users_cap()
    {
        const string PeriodKey = "2026-02";
        const int Cap = 4;

        var now = new DateTimeOffset(2026, 2, 15, 12, 0, 0, TimeSpan.Zero);
        var user = await SeedUserAsync().ConfigureAwait(true);

        await TakeSequentiallyAsync(user, count: 3, monthlyLimit: 500, Cap, now).ConfigureAwait(true);

        var receipts = await SeedReceiptsAsync(user, Racers, now).ConfigureAwait(true);
        var results = await RaceAsync(receipts, user, monthlyLimit: 500, Cap, now).ConfigureAwait(true);

        Assert.Equal(1, results.Count(r => r.Outcome is QuotaReservationOutcome.Reserved));

        Assert.DoesNotContain(
            results,
            r => r.Outcome is QuotaReservationOutcome.GlobalQuotaExhausted);

        var (period, usage, reservations) = await ReadLedgerAsync(PeriodKey, user).ConfigureAwait(true);

        Assert.Equal(Cap, usage.PagesReserved);
        Assert.Equal(Cap, period.ReservedPages);
        Assert.Equal(Cap, reservations);

        var latecomer = await ReserveOnceAsync(user, monthlyLimit: 500, Cap, now).ConfigureAwait(true);

        Assert.Equal(QuotaReservationOutcome.UserCapReached, latecomer.Outcome);
    }

    [RequiresSqlServerFact]
    public async Task Parallel_callers_finding_no_month_open_exactly_one_between_them()
    {
        const string PeriodKey = "2026-03";
        const int Openers = 6;

        var now = new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero);
        var user = await SeedUserAsync().ConfigureAwait(true);
        var receipts = await SeedReceiptsAsync(user, Openers, now).ConfigureAwait(true);

        var results = await RaceAsync(receipts, user, monthlyLimit: 500, userCap: 500, now)
            .ConfigureAwait(true);

        var reserved = results.Count(r => r.Outcome is QuotaReservationOutcome.Reserved);

        Assert.True(reserved >= 1, "Nobody opened the month.");

        Assert.DoesNotContain(
            results,
            r => r.Outcome is QuotaReservationOutcome.GlobalQuotaExhausted
                or QuotaReservationOutcome.UserCapReached);

        await using var context = _database.CreateContext();

        Assert.Equal(
            1,
            await context.AnalysisQuotaPeriods
                .CountAsync(p => p.PeriodKey == PeriodKey)
                .ConfigureAwait(true));

        Assert.Equal(
            1,
            await context.UserQuotaUsages
                .CountAsync(u => u.UserId == user && u.PeriodKey == PeriodKey)
                .ConfigureAwait(true));

        var (period, usage, reservations) = await ReadLedgerAsync(PeriodKey, user).ConfigureAwait(true);

        Assert.Equal(reserved, period.ReservedPages);
        Assert.Equal(reserved, usage.PagesReserved);
        Assert.Equal(reserved, reservations);
        Assert.Equal(500, period.LimitPages);
    }

    private static SqlQuotaReservationService CreateService(
        KvittonDbContext context,
        int monthlyLimit,
        int userCap)
    {
        var options = Options.Create(new ReceiptAnalysisQuotaOptions
        {
            MonthlyPageLimit = monthlyLimit,
            DefaultUserMonthlyPages = userCap,
        });

        return new SqlQuotaReservationService(
            context,
            new CalendarMonthQuotaPeriodCalculator(),
            options,
            NullLogger<SqlQuotaReservationService>.Instance);
    }

    private async Task<QuotaReservationResult[]> RaceAsync(
        IReadOnlyList<ReceiptId> receipts,
        Guid userId,
        int monthlyLimit,
        int userCap,
        DateTimeOffset now)
    {
        var contexts = receipts.Select(_ => _database.CreateContext()).ToArray();

        try
        {
            foreach (var context in contexts)
            {
                await context.Database.OpenConnectionAsync().ConfigureAwait(true);
            }

            using var gate = new SemaphoreSlim(0, receipts.Count);

            var attempts = receipts
                .Select((receipt, index) => Task.Run(async () =>
                {
                    await gate.WaitAsync().ConfigureAwait(false);

                    return await CreateService(contexts[index], monthlyLimit, userCap)
                        .ReserveAsync(receipt, userId, pages: 1, now)
                        .ConfigureAwait(false);
                }))
                .ToArray();

            gate.Release(receipts.Count);

            return await Task.WhenAll(attempts).ConfigureAwait(true);
        }
        finally
        {
            foreach (var context in contexts)
            {
                await context.DisposeAsync().ConfigureAwait(true);
            }
        }
    }

    private async Task TakeSequentiallyAsync(
        Guid userId,
        int count,
        int monthlyLimit,
        int userCap,
        DateTimeOffset now)
    {
        for (var taken = 0; taken < count; taken++)
        {
            var result = await ReserveOnceAsync(userId, monthlyLimit, userCap, now)
                .ConfigureAwait(true);

            Assert.Equal(QuotaReservationOutcome.Reserved, result.Outcome);
        }
    }

    private async Task<QuotaReservationResult> ReserveOnceAsync(
        Guid userId,
        int monthlyLimit,
        int userCap,
        DateTimeOffset now)
    {
        var receipt = (await SeedReceiptsAsync(userId, count: 1, now).ConfigureAwait(true))[0];

        await using var context = _database.CreateContext();

        return await CreateService(context, monthlyLimit, userCap)
            .ReserveAsync(receipt, userId, pages: 1, now)
            .ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"racer-{id:N}@kvitton.test";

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

    private async Task<IReadOnlyList<ReceiptId>> SeedReceiptsAsync(
        Guid userId,
        int count,
        DateTimeOffset now)
    {
        var receipts = Enumerable
            .Range(0, count)
            .Select(_ => Receipt.Upload(ReceiptId.New(), userId, now))
            .ToArray();

        foreach (var receipt in receipts)
        {
            receipt.Queue(now);
        }

        await using var context = _database.CreateContext();

        context.Receipts.AddRange(receipts);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipts.Select(receipt => receipt.Id).ToArray();
    }

    private async Task<(AnalysisQuotaPeriod Period, UserQuotaUsage Usage, int Reservations)>
        ReadLedgerAsync(string periodKey, Guid userId)
    {
        await using var context = _database.CreateContext();

        var period = await context.AnalysisQuotaPeriods
            .AsNoTracking()
            .SingleAsync(p => p.PeriodKey == periodKey)
            .ConfigureAwait(true);

        var usage = await context.UserQuotaUsages
            .AsNoTracking()
            .SingleAsync(u => u.UserId == userId && u.PeriodKey == periodKey)
            .ConfigureAwait(true);

        var reservations = await context.AnalysisQuotaReservations
            .AsNoTracking()
            .CountAsync(r => r.UserId == userId && r.PeriodKey == periodKey)
            .ConfigureAwait(true);

        return (period, usage, reservations);
    }
}
