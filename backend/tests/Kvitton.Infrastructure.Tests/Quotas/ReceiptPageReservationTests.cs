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
public class ReceiptPageReservationTests
{
    private readonly SqlServerDatabase _database;

    public ReceiptPageReservationTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_page_that_was_taken_and_not_settled_is_outstanding()
    {
        var world = await ArrangeAsync().ConfigureAwait(true);

        var latest = await FindAsync(world.ReceiptId).ConfigureAwait(true);

        Assert.NotNull(latest);
        Assert.Equal(world.ReservationId, latest.Id);
        Assert.Equal(QuotaReservationStatus.Reserved, latest.Status);
        Assert.True(latest.IsOutstanding);
    }

    [RequiresSqlServerTheory]
    [InlineData(QuotaSettlement.Completed, QuotaReservationStatus.Completed)]
    [InlineData(QuotaSettlement.Released, QuotaReservationStatus.Released)]
    [InlineData(QuotaSettlement.Uncertain, QuotaReservationStatus.Uncertain)]
    public async Task A_settled_page_reads_as_what_it_was_settled_to(
        QuotaSettlement settlement,
        QuotaReservationStatus expected)
    {
        var world = await ArrangeAsync().ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            await CreateService(context)
                .SettleAsync(world.ReservationId, settlement, world.Now)
                .ConfigureAwait(true);
        }

        var latest = await FindAsync(world.ReceiptId).ConfigureAwait(true);

        Assert.NotNull(latest);
        Assert.Equal(expected, latest.Status);
        Assert.False(latest.IsOutstanding);
    }

    [RequiresSqlServerFact]
    public async Task The_latest_page_is_the_one_answered()
    {
        var world = await ArrangeAsync().ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            await CreateService(context)
                .SettleAsync(world.ReservationId, QuotaSettlement.Released, world.Now)
                .ConfigureAwait(true);
        }

        Guid second;

        await using (var context = _database.CreateContext())
        {
            var reserved = await CreateService(context)
                .ReserveAsync(world.ReceiptId, world.UserId, pages: 1, world.Now.AddMinutes(1))
                .ConfigureAwait(true);

            Assert.Equal(QuotaReservationOutcome.Reserved, reserved.Outcome);

            second = reserved.ReservationId;
        }

        var latest = await FindAsync(world.ReceiptId).ConfigureAwait(true);

        Assert.NotNull(latest);
        Assert.Equal(second, latest.Id);
        Assert.Equal(QuotaReservationStatus.Reserved, latest.Status);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_page_at_all_answers_nothing()
    {
        var userId = await SeedUserAsync().ConfigureAwait(true);

        var receiptId = await SeedReceiptAsync(
            userId,
            new DateTimeOffset(2031, 3, 15, 12, 0, 0, TimeSpan.Zero)).ConfigureAwait(true);

        Assert.Null(await FindAsync(receiptId).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task It_answers_about_the_receipt_it_was_asked_about()
    {
        var mine = await ArrangeAsync().ConfigureAwait(true);
        var other = await ArrangeAsync().ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            await CreateService(context)
                .SettleAsync(other.ReservationId, QuotaSettlement.Released, other.Now)
                .ConfigureAwait(true);
        }

        var latest = await FindAsync(mine.ReceiptId).ConfigureAwait(true);

        Assert.NotNull(latest);
        Assert.Equal(mine.ReservationId, latest.Id);
        Assert.Equal(QuotaReservationStatus.Reserved, latest.Status);
    }

    [RequiresSqlServerFact]
    public async Task The_lookup_tracks_nothing()
    {
        var world = await ArrangeAsync().ConfigureAwait(true);

        await using var context = _database.CreateContext();

        await CreateService(context).FindLatestForReceiptAsync(world.ReceiptId).ConfigureAwait(true);

        Assert.Empty(context.ChangeTracker.Entries<AnalysisQuotaReservation>());
    }

    [RequiresSqlServerFact]
    public async Task A_default_receipt_id_is_refused()
    {
        await using var context = _database.CreateContext();

        await Assert.ThrowsAsync<ArgumentException>(
            () => CreateService(context).FindLatestForReceiptAsync(default)).ConfigureAwait(true);
    }

    private static SqlQuotaReservationService CreateService(KvittonDbContext context) =>
        new(
            context,
            new CalendarMonthQuotaPeriodCalculator(),
            Options.Create(new ReceiptAnalysisQuotaOptions
            {
                MonthlyPageLimit = 500,
                DefaultUserMonthlyPages = 500,
            }),
            NullLogger<SqlQuotaReservationService>.Instance);

    private async Task<Ledger> ArrangeAsync()
    {
        var now = QuotaTestMonth.Next();

        var userId = await SeedUserAsync().ConfigureAwait(true);
        var receiptId = await SeedReceiptAsync(userId, now).ConfigureAwait(true);

        await using var context = _database.CreateContext();

        var reserved = await CreateService(context)
            .ReserveAsync(receiptId, userId, pages: 1, now)
            .ConfigureAwait(true);

        Assert.Equal(QuotaReservationOutcome.Reserved, reserved.Outcome);

        return new Ledger(userId, receiptId, reserved.ReservationId, now);
    }

    private async Task<ReceiptPageReservation?> FindAsync(ReceiptId receiptId)
    {
        await using var context = _database.CreateContext();

        return await CreateService(context)
            .FindLatestForReceiptAsync(receiptId)
            .ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"evidence-{id:N}@kvitton.test";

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
        receipt.BeginProcessing(now);

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private sealed record Ledger(
        Guid UserId,
        ReceiptId ReceiptId,
        Guid ReservationId,
        DateTimeOffset Now);
}
