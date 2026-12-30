using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class ReceiptQueueTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public ReceiptQueueTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Two_workers_cannot_both_claim_the_same_receipt()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var receiptId = await SeedQueuedAsync(owner, Noon).ConfigureAwait(true);

        await using var first = _database.CreateContext();
        await using var second = _database.CreateContext();

        var mine = await first.Receipts.SingleAsync(r => r.Id == receiptId).ConfigureAwait(true);
        var theirs = await second.Receipts.SingleAsync(r => r.Id == receiptId).ConfigureAwait(true);

        mine.BeginProcessing(Noon);
        theirs.BeginProcessing(Noon);

        await first.SaveChangesAsync().ConfigureAwait(true);

        await Assert
            .ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync())
            .ConfigureAwait(true);

        var claimed = await ReadAsync(receiptId).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.Processing, claimed.Status);

        Assert.Equal(1, claimed.ProcessingAttemptCount);
    }

    [RequiresSqlServerFact]
    public async Task A_claimed_receipt_cannot_be_claimed_again()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var receiptId = await SeedQueuedAsync(owner, Noon).ConfigureAwait(true);

        await using (var claiming = _database.CreateContext())
        {
            var receipt = await claiming.Receipts.SingleAsync(r => r.Id == receiptId).ConfigureAwait(true);

            receipt.BeginProcessing(Noon);

            await claiming.SaveChangesAsync().ConfigureAwait(true);
        }

        var reloaded = await ReadAsync(receiptId).ConfigureAwait(true);

        Assert.Throws<InvalidReceiptTransitionException>(() => reloaded.BeginProcessing(Noon));
    }

    [RequiresSqlServerFact]
    public async Task The_oldest_queued_receipt_comes_first_whoever_owns_it()
    {
        var earlyOwner = await SeedUserAsync().ConfigureAwait(true);
        var lateOwner = await SeedUserAsync().ConfigureAwait(true);

        var late = await SeedQueuedAsync(lateOwner, Noon.AddHours(2)).ConfigureAwait(true);
        var early = await SeedQueuedAsync(earlyOwner, Noon).ConfigureAwait(true);

        var queue = await QueueAsync(early, late).ConfigureAwait(true);

        Assert.Equal(early, queue[0].Id);
        Assert.Equal(earlyOwner, queue[0].UserId);
        Assert.Equal(late, queue[1].Id);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_that_waited_a_month_goes_before_this_mornings()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var patient = await SeedQueuedAsync(owner, Noon.AddMonths(-1)).ConfigureAwait(true);
        var fresh = await SeedQueuedAsync(owner, Noon).ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            var receipt = await context.Receipts.SingleAsync(r => r.Id == patient).ConfigureAwait(true);

            receipt.WaitForQuota(
                ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                Noon.AddMonths(-1),
                Noon);

            receipt.Requeue(Noon.AddMinutes(1));

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        var queue = await QueueAsync(patient, fresh).ConfigureAwait(true);

        Assert.Equal(patient, queue[0].Id);
    }

    [RequiresSqlServerFact]
    public async Task Receipts_in_any_other_state_are_not_in_the_queue()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var uploaded = ReceiptId.New();
        var processing = ReceiptId.New();
        var waiting = ReceiptId.New();
        var reviewing = ReceiptId.New();

        await using (var context = _database.CreateContext())
        {
            var stillUploading = Receipt.Upload(uploaded, owner, Noon);

            var claimed = Receipt.Upload(processing, owner, Noon);
            claimed.Queue(Noon);
            claimed.BeginProcessing(Noon);

            var parked = Receipt.Upload(waiting, owner, Noon);
            parked.Queue(Noon);
            parked.WaitForQuota(ReceiptWaitingReason.UserMonthlyCapReached, Noon, null);

            var read = Receipt.Upload(reviewing, owner, Noon);
            read.Queue(Noon);
            read.BeginProcessing(Noon);
            read.CompleteExtraction(Noon);

            context.Receipts.AddRange(stillUploading, claimed, parked, read);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        var queue = await QueueAsync(uploaded, processing, waiting, reviewing).ConfigureAwait(true);

        Assert.Empty(queue);
    }

    [RequiresSqlServerFact]
    public async Task A_deleted_receipt_leaves_the_queue()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var receiptId = await SeedQueuedAsync(owner, Noon).ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            var receipt = await context.Receipts.SingleAsync(r => r.Id == receiptId).ConfigureAwait(true);

            context.Entry(receipt).Property<DateTimeOffset?>("DeletedAtUtc").CurrentValue = Noon;

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        Assert.Empty(await QueueAsync(receiptId).ConfigureAwait(true));
    }

    private async Task<IReadOnlyList<Application.Receipts.QueuedReceipt>> QueueAsync(
        params ReceiptId[] mine)
    {
        await using var context = _database.CreateContext();

        var queue = await SqlReceiptRepository.NextQueued(context)
            .ToListAsync()
            .ConfigureAwait(true);

        return [.. queue.Where(queued => mine.Contains(queued.Id))];
    }

    private async Task<Receipt> ReadAsync(ReceiptId id)
    {
        await using var context = _database.CreateContext();

        return await context.Receipts
            .AsNoTracking()
            .SingleAsync(receipt => receipt.Id == id)
            .ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"queue-{id:N}@kvitton.test";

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

    private async Task<ReceiptId> SeedQueuedAsync(Guid userId, DateTimeOffset arrivedAtUtc)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, arrivedAtUtc);

        receipt.Queue(arrivedAtUtc);

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }
}
