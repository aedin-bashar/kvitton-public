using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class StuckReceiptQueueTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(15);

    private readonly SqlServerDatabase _database;

    public StuckReceiptQueueTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_claim_older_than_the_timeout_is_stuck_and_the_boundary_is_not()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var cutoff = Noon - Timeout;

        var abandoned = await SeedProcessingAsync(owner, cutoff.AddSeconds(-1)).ConfigureAwait(true);
        var exactly = await SeedProcessingAsync(owner, cutoff).ConfigureAwait(true);
        var running = await SeedProcessingAsync(owner, cutoff.AddSeconds(1)).ConfigureAwait(true);

        var stuck = await StuckAsync(cutoff, abandoned, exactly, running).ConfigureAwait(true);

        Assert.Equal([abandoned], stuck);
    }

    [RequiresSqlServerFact]
    public async Task The_longest_abandoned_claim_comes_first_whoever_owns_it()
    {
        var recentOwner = await SeedUserAsync().ConfigureAwait(true);
        var ancientOwner = await SeedUserAsync().ConfigureAwait(true);

        var recent = await SeedProcessingAsync(recentOwner, Noon.AddMinutes(-20)).ConfigureAwait(true);
        var ancient = await SeedProcessingAsync(ancientOwner, Noon.AddDays(-3)).ConfigureAwait(true);

        var stuck = await StuckAsync(Noon - Timeout, recent, ancient).ConfigureAwait(true);

        Assert.Equal([ancient, recent], stuck);
    }

    [RequiresSqlServerFact]
    public async Task A_claim_with_no_stamp_is_stuck_and_sorts_to_the_front()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var stamped = await SeedProcessingAsync(owner, Noon.AddDays(-3)).ConfigureAwait(true);
        var unstamped = await SeedProcessingAsync(owner, Noon.AddDays(-1)).ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            var receipt = await context.Receipts
                .SingleAsync(r => r.Id == unstamped)
                .ConfigureAwait(true);

            context.Entry(receipt)
                .Property(r => r.LastProcessingAttemptAtUtc)
                .CurrentValue = null;

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        var stuck = await StuckAsync(Noon - Timeout, stamped, unstamped).ConfigureAwait(true);

        Assert.Equal([unstamped, stamped], stuck);
    }

    [RequiresSqlServerFact]
    public async Task Receipts_in_any_other_state_are_not_in_the_queue()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var queued = ReceiptId.New();
        var waiting = ReceiptId.New();
        var failed = ReceiptId.New();
        var reviewing = ReceiptId.New();

        var long_ago = Noon.AddDays(-3);

        await using (var context = _database.CreateContext())
        {
            var fresh = Receipt.Upload(queued, owner, long_ago);
            fresh.Queue(long_ago);

            var parked = Receipt.Upload(waiting, owner, long_ago);
            parked.Queue(long_ago);
            parked.BeginProcessing(long_ago);
            parked.WaitForQuota(ReceiptWaitingReason.UserMonthlyCapReached, long_ago, null);

            var broken = Receipt.Upload(failed, owner, long_ago);
            broken.Queue(long_ago);
            broken.BeginProcessing(long_ago);
            broken.Fail(ReceiptFailureReason.ProviderError, long_ago);

            var read = Receipt.Upload(reviewing, owner, long_ago);
            read.Queue(long_ago);
            read.BeginProcessing(long_ago);
            read.CompleteExtraction(long_ago);

            context.Receipts.AddRange(fresh, parked, broken, read);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        var stuck = await StuckAsync(Noon - Timeout, queued, waiting, failed, reviewing)
            .ConfigureAwait(true);

        Assert.Empty(stuck);
    }

    [RequiresSqlServerFact]
    public async Task A_deleted_receipt_leaves_the_recovery_queue()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var receiptId = await SeedProcessingAsync(owner, Noon.AddDays(-1)).ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            var receipt = await context.Receipts.SingleAsync(r => r.Id == receiptId).ConfigureAwait(true);

            context.Entry(receipt).Property<DateTimeOffset?>("DeletedAtUtc").CurrentValue = Noon;

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        Assert.Empty(await StuckAsync(Noon - Timeout, receiptId).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_batch_takes_the_front_of_the_queue()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        for (var hours = 1; hours <= 3; hours++)
        {
            await SeedProcessingAsync(owner, Noon.AddHours(-hours)).ConfigureAwait(true);
        }

        var whole = await QueueAsync(Noon - Timeout, limit: 10_000).ConfigureAwait(true);

        Assert.True(whole.Count >= 3, "The queue should hold at least this test's three receipts.");

        var batch = await QueueAsync(Noon - Timeout, limit: 2).ConfigureAwait(true);

        Assert.Equal(whole.Take(2), batch);
    }

    private async Task<List<ReceiptId>> StuckAsync(
        DateTimeOffset claimedBeforeUtc,
        params ReceiptId[] mine)
    {
        var queue = await QueueAsync(claimedBeforeUtc, limit: 10_000).ConfigureAwait(true);

        return [.. queue.Where(mine.Contains)];
    }

    private async Task<List<ReceiptId>> QueueAsync(DateTimeOffset claimedBeforeUtc, int limit)
    {
        await using var context = _database.CreateContext();

        return await SqlReceiptRepository
            .StuckProcessing(context, claimedBeforeUtc, limit)
            .Select(receipt => receipt.Id)
            .ToListAsync()
            .ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"stuck-{id:N}@kvitton.test";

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

    private async Task<ReceiptId> SeedProcessingAsync(Guid userId, DateTimeOffset claimedAt)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, claimedAt);

        receipt.Queue(claimedAt);
        receipt.BeginProcessing(claimedAt);

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }
}
