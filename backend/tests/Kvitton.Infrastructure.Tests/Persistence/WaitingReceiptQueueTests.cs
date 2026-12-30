using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class WaitingReceiptQueueTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset NextRenewal = new(2026, 9, 1, 0, 15, 0, TimeSpan.Zero);

    private static readonly ReceiptWaitingReason[] ResolvableBeforeTheDate =
    [
        ReceiptWaitingReason.UserMonthlyCapReached,
        ReceiptWaitingReason.ProviderUnavailable,
    ];

    private readonly SqlServerDatabase _database;

    public WaitingReceiptQueueTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_capped_receipt_is_due_and_a_spent_month_is_not()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var capped = await SeedWaitingAsync(
            owner,
            ReceiptWaitingReason.UserMonthlyCapReached,
            Noon,
            NextRenewal).ConfigureAwait(true);

        var month = await SeedWaitingAsync(
            owner,
            ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
            Noon,
            NextRenewal).ConfigureAwait(true);

        var due = await DueAsync(Noon, capped, month).ConfigureAwait(true);

        Assert.Equal([capped], due);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_retry_date_is_due()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var throttled = await SeedWaitingAsync(
            owner,
            ReceiptWaitingReason.ProviderUnavailable,
            Noon,
            retryAt: null).ConfigureAwait(true);

        var due = await DueAsync(Noon, throttled).ConfigureAwait(true);

        Assert.Equal([throttled], due);
    }

    [RequiresSqlServerFact]
    public async Task A_spent_month_becomes_due_on_its_retry_date()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var month = await SeedWaitingAsync(
            owner,
            ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
            Noon,
            NextRenewal).ConfigureAwait(true);

        Assert.Empty(await DueAsync(NextRenewal.AddSeconds(-1), month).ConfigureAwait(true));
        Assert.Equal([month], await DueAsync(NextRenewal, month).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task The_longest_wait_comes_first_whoever_owns_it()
    {
        var patientOwner = await SeedUserAsync().ConfigureAwait(true);
        var recentOwner = await SeedUserAsync().ConfigureAwait(true);

        var recent = await SeedWaitingAsync(
            recentOwner,
            ReceiptWaitingReason.UserMonthlyCapReached,
            Noon,
            NextRenewal).ConfigureAwait(true);

        var patient = await SeedWaitingAsync(
            patientOwner,
            ReceiptWaitingReason.UserMonthlyCapReached,
            Noon.AddMonths(-1),
            NextRenewal).ConfigureAwait(true);

        var due = await DueAsync(Noon, recent, patient).ConfigureAwait(true);

        Assert.Equal([patient, recent], due);
    }

    [RequiresSqlServerFact]
    public async Task A_bounced_receipt_keeps_its_place_at_the_front()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var patient = await SeedWaitingAsync(
            owner,
            ReceiptWaitingReason.UserMonthlyCapReached,
            Noon.AddMonths(-1),
            NextRenewal).ConfigureAwait(true);

        var recent = await SeedWaitingAsync(
            owner,
            ReceiptWaitingReason.UserMonthlyCapReached,
            Noon,
            NextRenewal).ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            var receipt = await context.Receipts.SingleAsync(r => r.Id == patient).ConfigureAwait(true);

            for (var bounce = 1; bounce <= 3; bounce++)
            {
                receipt.Requeue(Noon.AddMinutes(bounce));
                receipt.WaitForQuota(
                    ReceiptWaitingReason.UserMonthlyCapReached,
                    Noon.AddMinutes(bounce),
                    NextRenewal);
            }

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        var due = await DueAsync(Noon.AddHours(1), patient, recent).ConfigureAwait(true);

        Assert.Equal([patient, recent], due);
    }

    [RequiresSqlServerFact]
    public async Task Receipts_in_any_other_state_are_not_in_the_queue()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var queued = ReceiptId.New();
        var processing = ReceiptId.New();
        var failed = ReceiptId.New();
        var reviewing = ReceiptId.New();

        await using (var context = _database.CreateContext())
        {
            var waiting = Receipt.Upload(queued, owner, Noon);
            waiting.Queue(Noon);

            var claimed = Receipt.Upload(processing, owner, Noon);
            claimed.Queue(Noon);
            claimed.BeginProcessing(Noon);

            var broken = Receipt.Upload(failed, owner, Noon);
            broken.Queue(Noon);
            broken.BeginProcessing(Noon);
            broken.Fail(ReceiptFailureReason.ProviderError, Noon);

            var read = Receipt.Upload(reviewing, owner, Noon);
            read.Queue(Noon);
            read.BeginProcessing(Noon);
            read.CompleteExtraction(Noon);

            context.Receipts.AddRange(waiting, claimed, broken, read);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        var due = await DueAsync(NextRenewal, queued, processing, failed, reviewing)
            .ConfigureAwait(true);

        Assert.Empty(due);
    }

    [RequiresSqlServerFact]
    public async Task A_deleted_receipt_leaves_the_waiting_queue()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var receiptId = await SeedWaitingAsync(
            owner,
            ReceiptWaitingReason.UserMonthlyCapReached,
            Noon,
            NextRenewal).ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            var receipt = await context.Receipts.SingleAsync(r => r.Id == receiptId).ConfigureAwait(true);

            context.Entry(receipt).Property<DateTimeOffset?>("DeletedAtUtc").CurrentValue = Noon;

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        Assert.Empty(await DueAsync(Noon, receiptId).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_batch_takes_the_front_of_the_queue()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        for (var hours = 1; hours <= 3; hours++)
        {
            await SeedWaitingAsync(
                owner,
                ReceiptWaitingReason.UserMonthlyCapReached,
                Noon.AddHours(-hours),
                NextRenewal).ConfigureAwait(true);
        }

        var whole = await QueueAsync(Noon, limit: 10_000).ConfigureAwait(true);

        Assert.True(whole.Count >= 3, "The queue should hold at least this test's three receipts.");

        var batch = await QueueAsync(Noon, limit: 2).ConfigureAwait(true);

        Assert.Equal(whole.Take(2), batch);
    }

    private async Task<List<ReceiptId>> DueAsync(DateTimeOffset dueAtUtc, params ReceiptId[] mine)
    {
        var queue = await QueueAsync(dueAtUtc, limit: 10_000).ConfigureAwait(true);

        return [.. queue.Where(mine.Contains)];
    }

    private async Task<List<ReceiptId>> QueueAsync(DateTimeOffset dueAtUtc, int limit)
    {
        await using var context = _database.CreateContext();

        return await SqlReceiptRepository
            .Requeueable(context, ResolvableBeforeTheDate, dueAtUtc, limit)
            .Select(receipt => receipt.Id)
            .ToListAsync()
            .ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"waiting-{id:N}@kvitton.test";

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

    private async Task<ReceiptId> SeedWaitingAsync(
        Guid userId,
        ReceiptWaitingReason reason,
        DateTimeOffset waitingSince,
        DateTimeOffset? retryAt)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, waitingSince);

        receipt.Queue(waitingSince);
        receipt.WaitForQuota(reason, waitingSince, retryAt);

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }
}
