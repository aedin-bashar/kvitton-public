using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Tests.Database;

namespace Kvitton.Infrastructure.Tests.Pipeline;

[Collection(SqlServerCollection.Name)]
public class QuotaExhaustionPipelineTests
{
    private readonly SqlServerDatabase _database;

    public QuotaExhaustionPipelineTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task The_month_running_out_parks_the_next_receipt_and_sends_nothing()
    {
        await using var world = await NewWorldAsync(monthlyPageLimit: 2, defaultUserMonthlyPages: 500).ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var spent = new[]
        {
            await world.UploadAsync(user).ConfigureAwait(true),
            await NextMinuteAsync(world, user).ConfigureAwait(true),
        };

        var refused = await NextMinuteAsync(world, user).ConfigureAwait(true);

        var passes = await world.DrainAsync().ConfigureAwait(true);

        Assert.Equal(3, passes.Count);

        foreach (var id in spent)
        {
            Assert.Equal(ReceiptStatus.NeedsReview, (await world.ReceiptAsync(id).ConfigureAwait(true)).Status);
        }

        var parked = await world.ReceiptAsync(refused).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.WaitingForQuota, parked.Status);
        Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, parked.WaitingReason);
        Assert.Null(parked.FailureReason);

        Assert.Equal(world.Calendar.NextRenewalAtUtc(world.Clock.UtcNow), parked.NextAutomaticRetryAtUtc);
        Assert.Equal(world.Clock.UtcNow, parked.WaitingSinceUtc);

        Assert.DoesNotContain(refused, world.Analyzer.Asked);
        Assert.Null(await world.PageAsync(refused).ConfigureAwait(true));
        Assert.Empty(await world.AttemptsAsync(refused).ConfigureAwait(true));
        Assert.Equal(0, parked.ProcessingAttemptCount);

        var ledger = await world.LedgerAsync(user).ConfigureAwait(true);

        Assert.NotNull(ledger.Period);
        Assert.Equal(2, ledger.Period.CompletedPages);
        Assert.Equal(0, ledger.Period.ReservedPages);
        Assert.Equal(0, ledger.Period.AvailablePages);
        Assert.Equal(2, ledger.Reservations);
    }

    [RequiresSqlServerFact]
    public async Task A_users_cap_running_out_stops_that_user_and_nobody_else()
    {
        await using var world = await NewWorldAsync(monthlyPageLimit: 500, defaultUserMonthlyPages: 1).ConfigureAwait(true);

        var capped = await world.NewUserAsync().ConfigureAwait(true);
        var other = await world.NewUserAsync().ConfigureAwait(true);

        var spent = await world.UploadAsync(capped).ConfigureAwait(true);

        world.Clock.Advance(TimeSpan.FromMinutes(1));

        var refused = await world.UploadAsync(capped).ConfigureAwait(true);

        world.Clock.Advance(TimeSpan.FromMinutes(1));

        var stranger = await world.UploadAsync(other).ConfigureAwait(true);

        await world.DrainAsync().ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.NeedsReview, (await world.ReceiptAsync(spent).ConfigureAwait(true)).Status);

        var parked = await world.ReceiptAsync(refused).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.WaitingForQuota, parked.Status);
        Assert.Equal(ReceiptWaitingReason.UserMonthlyCapReached, parked.WaitingReason);
        Assert.DoesNotContain(refused, world.Analyzer.Asked);

        Assert.Equal(ReceiptStatus.NeedsReview, (await world.ReceiptAsync(stranger).ConfigureAwait(true)).Status);

        var mine = await world.LedgerAsync(capped).ConfigureAwait(true);
        var theirs = await world.LedgerAsync(other).ConfigureAwait(true);

        Assert.Equal(1, mine.Usage?.PagesUsed);
        Assert.Equal(1, theirs.Usage?.PagesUsed);
        Assert.Equal(2, mine.Period?.CompletedPages);
    }

    [RequiresSqlServerFact]
    public async Task A_refusal_leaves_the_months_counters_exactly_as_it_found_them()
    {
        await using var world = await NewWorldAsync(monthlyPageLimit: 500, defaultUserMonthlyPages: 1).ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world.UploadAsync(user).ConfigureAwait(true);

        var first = await NextMinuteAsync(world, user).ConfigureAwait(true);
        var second = await NextMinuteAsync(world, user).ConfigureAwait(true);

        var passes = await world.DrainAsync().ConfigureAwait(true);

        Assert.Equal(
            [
                ReceiptProcessingOutcome.Extracted,
                ReceiptProcessingOutcome.Waiting,
                ReceiptProcessingOutcome.Waiting,
            ],
            passes.Select(pass => pass.Result.Outcome));

        var ledger = await world.LedgerAsync(user).ConfigureAwait(true);

        Assert.NotNull(ledger.Period);
        Assert.Equal(0, ledger.Period.ReservedPages);
        Assert.Equal(1, ledger.Period.CompletedPages);
        Assert.Equal(499, ledger.Period.AvailablePages);

        Assert.NotNull(ledger.Usage);
        Assert.Equal(0, ledger.Usage.PagesReserved);
        Assert.Equal(1, ledger.Usage.PagesUsed);
        Assert.Equal(1, ledger.Reservations);

        foreach (var id in new[] { first, second })
        {
            var parked = await world.ReceiptAsync(id).ConfigureAwait(true);

            Assert.Equal(ReceiptStatus.WaitingForQuota, parked.Status);
            Assert.Equal(ReceiptWaitingReason.UserMonthlyCapReached, parked.WaitingReason);
        }
    }

    [RequiresSqlServerFact]
    public async Task A_provider_that_reports_exhaustion_closes_the_month_and_parks_the_queue()
    {
        await using var world = await NewWorldAsync(monthlyPageLimit: 500, defaultUserMonthlyPages: 500).ConfigureAwait(true);

        var refuser = await world.NewUserAsync().ConfigureAwait(true);
        var stranger = await world.NewUserAsync().ConfigureAwait(true);

        var refused = await world.UploadAsync(refuser).ConfigureAwait(true);

        var behind = new[]
        {
            await NextMinuteAsync(world, refuser).ConfigureAwait(true),
            await NextMinuteAsync(world, stranger).ConfigureAwait(true),
        };

        world.Analyzer.Answer(
            refused,
            ReceiptAnalysisResult.QuotaExhausted(
                errorCode: "403",
                errorDetail: "Out of call volume quota for FormRecognizer F0 pricing tier."));

        var refusal = await world.ProcessNextAsync().ConfigureAwait(true);

        Assert.NotNull(refusal);
        Assert.Equal(refused, refusal.Id);
        Assert.Equal(ReceiptProcessingOutcome.Waiting, refusal.Result.Outcome);
        Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, refusal.Result.WaitingReason);
        Assert.Equal(behind.Length, refusal.Result.QueuedReceiptsParked);

        var refusedAtUtc = world.Clock.UtcNow;
        var retryAtUtc = world.Calendar.NextRenewalAtUtc(refusedAtUtc);

        var ledger = await world.LedgerAsync(refuser).ConfigureAwait(true);

        Assert.NotNull(ledger.Period);
        Assert.True(ledger.Period.ProviderReportedExhausted);
        Assert.Equal(refusedAtUtc, ledger.Period.ProviderExhaustedAtUtc);

        Assert.Equal(0, ledger.Period.CompletedPages);
        Assert.Equal(0, ledger.Period.ReservedPages);
        Assert.Equal(0, ledger.Period.AvailablePages);

        var parked = await world.ReceiptAsync(refused).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.WaitingForQuota, parked.Status);
        Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, parked.WaitingReason);
        Assert.Null(parked.FailureReason);
        Assert.Equal(refusedAtUtc, parked.WaitingSinceUtc);
        Assert.Equal(retryAtUtc, parked.NextAutomaticRetryAtUtc);
        Assert.Equal(QuotaReservationStatus.Released, await world.PageAsync(refused).ConfigureAwait(true));

        foreach (var id in behind)
        {
            var swept = await world.ReceiptAsync(id).ConfigureAwait(true);

            Assert.Equal(ReceiptStatus.WaitingForQuota, swept.Status);
            Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, swept.WaitingReason);
            Assert.Equal(refusedAtUtc, swept.WaitingSinceUtc);
            Assert.Equal(retryAtUtc, swept.NextAutomaticRetryAtUtc);

            Assert.DoesNotContain(id, world.Analyzer.Asked);
            Assert.Null(await world.PageAsync(id).ConfigureAwait(true));
            Assert.Empty(await world.AttemptsAsync(id).ConfigureAwait(true));
            Assert.Equal(0, swept.ProcessingAttemptCount);
        }

        Assert.Equal(refused, Assert.Single(world.Analyzer.Asked));

        var after = await NextMinuteAsync(world, stranger).ConfigureAwait(true);

        var next = await world.ProcessNextAsync().ConfigureAwait(true);

        Assert.NotNull(next);
        Assert.Equal(after, next.Id);
        Assert.Equal(ReceiptProcessingOutcome.Waiting, next.Result.Outcome);
        Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, next.Result.WaitingReason);

        Assert.Equal(0, next.Result.QueuedReceiptsParked);
        Assert.DoesNotContain(after, world.Analyzer.Asked);
        Assert.Null(await world.PageAsync(after).ConfigureAwait(true));
        Assert.Empty(await world.AttemptsAsync(after).ConfigureAwait(true));

        var closed = await world.LedgerAsync(stranger).ConfigureAwait(true);

        Assert.True(closed.Period?.ProviderReportedExhausted);
        Assert.Equal(refusedAtUtc, closed.Period?.ProviderExhaustedAtUtc);
    }

    private static Task<ReceiptId> NextMinuteAsync(PipelineWorld world, Guid userId)
    {
        world.Clock.Advance(TimeSpan.FromMinutes(1));

        return world.UploadAsync(userId);
    }

    private Task<PipelineWorld> NewWorldAsync(int monthlyPageLimit, int defaultUserMonthlyPages) =>
        PipelineWorld.CreateAsync(_database, monthlyPageLimit, defaultUserMonthlyPages);
}
