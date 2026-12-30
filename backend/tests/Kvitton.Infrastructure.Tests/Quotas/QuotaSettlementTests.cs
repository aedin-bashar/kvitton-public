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
public class QuotaSettlementTests
{
    private static int _nextMonth;

    private readonly SqlServerDatabase _database;

    public QuotaSettlementTests(SqlServerDatabase database)
    {
        _database = database;
    }

    [RequiresSqlServerFact]
    public async Task Completing_moves_the_page_from_held_to_spent_on_both_ledgers()
    {
        var world = await ArrangeAsync().ConfigureAwait(true);

        var settled = await SettleAsync(world.ReservationId, QuotaSettlement.Completed, world.Now)
            .ConfigureAwait(true);

        Assert.True(settled);

        var (period, usage, reservation) = await ReadAsync(world).ConfigureAwait(true);

        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(1, period.CompletedPages);
        Assert.Equal(0, usage.PagesReserved);
        Assert.Equal(1, usage.PagesUsed);

        Assert.Equal(QuotaReservationStatus.Completed, reservation.Status);
        Assert.Equal(world.Now, reservation.CompletedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task Releasing_gives_the_page_back_and_spends_nothing()
    {
        var world = await ArrangeAsync().ConfigureAwait(true);

        await SettleAsync(world.ReservationId, QuotaSettlement.Released, world.Now)
            .ConfigureAwait(true);

        var (period, usage, reservation) = await ReadAsync(world).ConfigureAwait(true);

        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(0, period.CompletedPages);
        Assert.Equal(0, usage.PagesReserved);
        Assert.Equal(0, usage.PagesUsed);

        Assert.Equal(QuotaReservationStatus.Released, reservation.Status);

        Assert.Null(reservation.CompletedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task An_uncertain_outcome_spends_the_page_and_says_so_on_the_row()
    {
        var world = await ArrangeAsync().ConfigureAwait(true);

        await SettleAsync(world.ReservationId, QuotaSettlement.Uncertain, world.Now)
            .ConfigureAwait(true);

        var (period, usage, reservation) = await ReadAsync(world).ConfigureAwait(true);

        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(1, period.CompletedPages);
        Assert.Equal(1, usage.PagesUsed);

        Assert.Equal(QuotaReservationStatus.Uncertain, reservation.Status);
        Assert.Equal(world.Now, reservation.CompletedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task Settling_a_second_time_changes_nothing_and_says_it_did_nothing()
    {
        var world = await ArrangeAsync().ConfigureAwait(true);

        await SettleAsync(world.ReservationId, QuotaSettlement.Uncertain, world.Now)
            .ConfigureAwait(true);

        var again = await SettleAsync(
                world.ReservationId,
                QuotaSettlement.Completed,
                world.Now.AddMinutes(5))
            .ConfigureAwait(true);

        Assert.False(again);

        var (period, usage, reservation) = await ReadAsync(world).ConfigureAwait(true);

        Assert.Equal(1, period.CompletedPages);
        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(1, usage.PagesUsed);

        Assert.Equal(QuotaReservationStatus.Uncertain, reservation.Status);
        Assert.Equal(world.Now, reservation.CompletedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task Settling_a_reservation_that_does_not_exist_does_nothing()
    {
        await using var context = _database.CreateContext();

        var settled = await CreateService(context)
            .SettleAsync(
                Guid.NewGuid(),
                QuotaSettlement.Completed,
                new DateTimeOffset(2026, 8, 6, 12, 0, 0, TimeSpan.Zero))
            .ConfigureAwait(true);

        Assert.False(settled);
    }

    [RequiresSqlServerFact]
    public async Task A_released_page_can_be_taken_again()
    {
        var world = await ArrangeAsync(monthlyLimit: 1).ConfigureAwait(true);

        var refused = await ReserveAsync(world, monthlyLimit: 1).ConfigureAwait(true);

        Assert.Equal(QuotaReservationOutcome.GlobalQuotaExhausted, refused.Outcome);

        await SettleAsync(world.ReservationId, QuotaSettlement.Released, world.Now)
            .ConfigureAwait(true);

        var granted = await ReserveAsync(world, monthlyLimit: 1).ConfigureAwait(true);

        Assert.Equal(QuotaReservationOutcome.Reserved, granted.Outcome);
    }

    private static SqlQuotaReservationService CreateService(
        KvittonDbContext context,
        int monthlyLimit = 500,
        int userCap = 500)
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

    private async Task<Ledger> ArrangeAsync(int monthlyLimit = 500)
    {
        var monthOffset = Interlocked.Increment(ref _nextMonth) - 1;
        var now = new DateTimeOffset(
            3000 + (monthOffset / 12),
            1 + (monthOffset % 12),
            15,
            12,
            0,
            0,
            TimeSpan.Zero);

        var userId = await SeedUserAsync().ConfigureAwait(true);
        var receiptId = await SeedReceiptAsync(userId, now).ConfigureAwait(true);

        await using var context = _database.CreateContext();

        var reserved = await CreateService(context, monthlyLimit)
            .ReserveAsync(receiptId, userId, pages: 1, now)
            .ConfigureAwait(true);

        Assert.Equal(QuotaReservationOutcome.Reserved, reserved.Outcome);

        return new Ledger(userId, reserved.ReservationId, reserved.PeriodKey, now);
    }

    private async Task<QuotaReservationResult> ReserveAsync(Ledger world, int monthlyLimit)
    {
        var receiptId = await SeedReceiptAsync(world.UserId, world.Now).ConfigureAwait(true);

        await using var context = _database.CreateContext();

        return await CreateService(context, monthlyLimit)
            .ReserveAsync(receiptId, world.UserId, pages: 1, world.Now)
            .ConfigureAwait(true);
    }

    private async Task<bool> SettleAsync(
        Guid reservationId,
        QuotaSettlement settlement,
        DateTimeOffset nowUtc)
    {
        await using var context = _database.CreateContext();

        return await CreateService(context)
            .SettleAsync(reservationId, settlement, nowUtc)
            .ConfigureAwait(true);
    }

    private async Task<(AnalysisQuotaPeriod Period, UserQuotaUsage Usage,
        AnalysisQuotaReservation Reservation)> ReadAsync(Ledger world)
    {
        await using var context = _database.CreateContext();

        var period = await context.AnalysisQuotaPeriods
            .AsNoTracking()
            .SingleAsync(p => p.PeriodKey == world.PeriodKey)
            .ConfigureAwait(true);

        var usage = await context.UserQuotaUsages
            .AsNoTracking()
            .SingleAsync(u => u.UserId == world.UserId && u.PeriodKey == world.PeriodKey)
            .ConfigureAwait(true);

        var reservation = await context.AnalysisQuotaReservations
            .AsNoTracking()
            .SingleAsync(r => r.Id == world.ReservationId)
            .ConfigureAwait(true);

        return (period, usage, reservation);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"settler-{id:N}@kvitton.test";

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

    private async Task<ReceiptId> SeedReceiptAsync(Guid userId, DateTimeOffset now)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, now);

        receipt.Queue(now);

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private sealed record Ledger(
        Guid UserId,
        Guid ReservationId,
        string PeriodKey,
        DateTimeOffset Now);
}
