using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Tests.Database;

namespace Kvitton.Infrastructure.Tests.Pipeline;

[Collection(SqlServerCollection.Name)]
public class WaitingReceiptPipelineTests
{
    private readonly SqlServerDatabase _database;

    public WaitingReceiptPipelineTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task The_queue_is_served_in_the_order_the_receipts_arrived()
    {
        await using var world = await NewWorldAsync(monthlyPageLimit: 500, defaultUserMonthlyPages: 500).ConfigureAwait(true);

        var first = await world.NewUserAsync().ConfigureAwait(true);
        var second = await world.NewUserAsync().ConfigureAwait(true);

        var arrived = new List<ReceiptId>();

        foreach (var owner in new[] { first, second, first, second })
        {
            arrived.Add(await world.UploadAsync(owner).ConfigureAwait(true));

            world.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var passes = await world.DrainAsync().ConfigureAwait(true);

        Assert.Equal(arrived, passes.Select(pass => pass.Id));
        Assert.Equal(arrived, world.Analyzer.Asked);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_that_was_bounced_keeps_its_place_in_the_queue()
    {
        await using var world = await NewWorldAsync(monthlyPageLimit: 500, defaultUserMonthlyPages: 1).ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var read = await world.UploadAsync(user).ConfigureAwait(true);

        world.Clock.Advance(TimeSpan.FromMinutes(1));

        var waitedLongest = await world.UploadAsync(user).ConfigureAwait(true);

        world.Clock.Advance(TimeSpan.FromMinutes(1));

        var waitedLess = await world.UploadAsync(user).ConfigureAwait(true);

        await world.DrainAsync(tick: TimeSpan.FromMinutes(1)).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.NeedsReview, (await world.ReceiptAsync(read).ConfigureAwait(true)).Status);

        var older = await world.ReceiptAsync(waitedLongest).ConfigureAwait(true);
        var newer = await world.ReceiptAsync(waitedLess).ConfigureAwait(true);

        Assert.Equal(ReceiptWaitingReason.UserMonthlyCapReached, older.WaitingReason);
        Assert.Equal(ReceiptWaitingReason.UserMonthlyCapReached, newer.WaitingReason);

        var parkedAtUtc = older.WaitingSinceUtc;
        var dueAtUtc = newer.NextAutomaticRetryAtUtc;

        Assert.NotNull(parkedAtUtc);
        Assert.NotNull(newer.WaitingSinceUtc);
        Assert.True(
            parkedAtUtc < newer.WaitingSinceUtc,
            "The two receipts were parked in the same instant, so this test proves nothing.");

        world.Clock.Advance(TimeSpan.FromHours(2));

        await world.SetCapAsync(user, 2).ConfigureAwait(true);

        Assert.Equal(2, await world.RequeueAsync().ConfigureAwait(true));

        var passes = await world.DrainAsync().ConfigureAwait(true);

        Assert.Equal([waitedLongest, waitedLess], passes.Select(pass => pass.Id));

        Assert.Equal(
            ReceiptStatus.NeedsReview,
            (await world.ReceiptAsync(waitedLongest).ConfigureAwait(true)).Status);

        var bouncedAgain = await world.ReceiptAsync(waitedLess).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.WaitingForQuota, bouncedAgain.Status);

        Assert.Equal(newer.WaitingSinceUtc, bouncedAgain.WaitingSinceUtc);
        Assert.Equal(dueAtUtc, bouncedAgain.NextAutomaticRetryAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task The_month_turning_over_requeues_the_waiting_receipts_with_nobody_touching_them()
    {
        await using var world = await NewWorldAsync(monthlyPageLimit: 1, defaultUserMonthlyPages: 500).ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var spent = world.PeriodKey;

        var read = await world.UploadAsync(user).ConfigureAwait(true);

        world.Clock.Advance(TimeSpan.FromMinutes(1));

        var waited = await world.UploadAsync(user).ConfigureAwait(true);

        await world.DrainAsync().ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.NeedsReview, (await world.ReceiptAsync(read).ConfigureAwait(true)).Status);

        var parked = await world.ReceiptAsync(waited).ConfigureAwait(true);

        Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, parked.WaitingReason);
        Assert.NotNull(parked.NextAutomaticRetryAtUtc);

        world.Clock.Advance(TimeSpan.FromDays(1));

        Assert.Equal(0, await world.RequeueAsync().ConfigureAwait(true));
        Assert.Equal(ReceiptStatus.WaitingForQuota, (await world.ReceiptAsync(waited).ConfigureAwait(true)).Status);

        world.Clock.MoveTo(parked.NextAutomaticRetryAtUtc.Value.AddMinutes(5));

        var renewed = world.PeriodKey;

        Assert.NotEqual(spent, renewed);

        var renewal = await world.RenewAsync().ConfigureAwait(true);

        Assert.Equal(QuotaPeriodRenewalOutcome.Opened, renewal.Outcome);
        Assert.Equal(renewed, renewal.PeriodKey);

        Assert.Equal(1, await world.RequeueAsync().ConfigureAwait(true));

        var passes = await world.DrainAsync().ConfigureAwait(true);

        var pass = Assert.Single(passes);

        Assert.Equal(waited, pass.Id);
        Assert.Equal(ReceiptProcessingOutcome.Extracted, pass.Result.Outcome);

        var processed = await world.ReceiptAsync(waited).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.NeedsReview, processed.Status);
        Assert.Equal(1, processed.ProcessingAttemptCount);

        var before = await world.LedgerAsync(user, spent).ConfigureAwait(true);
        var after = await world.LedgerAsync(user, renewed).ConfigureAwait(true);

        Assert.Equal(1, before.Period?.CompletedPages);
        Assert.Equal(1, before.Reservations);
        Assert.Equal(1, after.Period?.CompletedPages);
        Assert.Equal(1, after.Reservations);
    }

    private Task<PipelineWorld> NewWorldAsync(int monthlyPageLimit, int defaultUserMonthlyPages) =>
        PipelineWorld.CreateAsync(_database, monthlyPageLimit, defaultUserMonthlyPages);
}
