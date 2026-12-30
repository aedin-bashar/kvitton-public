using Kvitton.Application.Quotas;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Tests.Database;

namespace Kvitton.Infrastructure.Tests.Pipeline;

[Collection(SqlServerCollection.Name)]
public class StuckRecoveryPipelineTests
{
    private readonly SqlServerDatabase _database;

    public StuckRecoveryPipelineTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Graceful_stop_persists_a_late_provider_response_and_settles_the_page_once()
    {
        await using var world = await NewWorldAsync();
        var user = await world.NewUserAsync();
        var receipt = await world.UploadAsync(user);
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = new TaskCompletionSource<ReceiptAnalysisResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Analyzer.PendingResponse = token =>
        {
            sent.TrySetResult();
            return response.Task.WaitAsync(token);
        };

        using var worker = world.CreateProcessingWorker();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await worker.StartAsync(CancellationToken.None);
        await sent.Task.WaitAsync(deadline.Token);
        Assert.Equal(ReceiptStatus.Processing, (await world.ReceiptAsync(receipt)).Status);

        var stop = worker.StopAsync(deadline.Token);
        response.SetResult(ReceiptAnalysisResult.Succeeded(new ExtractedReceipt()));
        await stop;

        Assert.Equal(ReceiptStatus.NeedsReview, (await world.ReceiptAsync(receipt)).Status);
        Assert.Equal(QuotaReservationStatus.Completed, await world.PageAsync(receipt));
        Assert.Single(await world.AttemptsAsync(receipt));
        Assert.Equal(receipt, Assert.Single(world.Analyzer.Asked));
    }

    [RequiresSqlServerFact]
    public async Task A_run_that_died_holding_its_page_spends_it_and_fails_the_receipt()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var receipt = await world.UploadAsync(user).ConfigureAwait(true);

        await world.StrandAsync(receipt, user).ConfigureAwait(true);

        world.Clock.Advance(PipelineWorld.StuckAfter + TimeSpan.FromMinutes(1));

        var recovered = await world.RecoverAsync().ConfigureAwait(true);

        Assert.Equal(0, recovered.Requeued);
        Assert.Equal(1, recovered.Failed);

        var failed = await world.ReceiptAsync(receipt).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.Failed, failed.Status);
        Assert.Equal(ReceiptFailureReason.InternalError, failed.FailureReason);

        Assert.Equal(1, failed.ProcessingAttemptCount);

        Assert.Equal(QuotaReservationStatus.Uncertain, await world.PageAsync(receipt).ConfigureAwait(true));

        var ledger = await world.LedgerAsync(user).ConfigureAwait(true);

        Assert.Equal(1, ledger.Period?.CompletedPages);
        Assert.Equal(0, ledger.Period?.ReservedPages);
        Assert.Equal(1, ledger.Usage?.PagesUsed);
        Assert.Equal(0, ledger.Usage?.PagesReserved);

        Assert.Empty(world.Analyzer.Asked);
    }

    [RequiresSqlServerTheory]
    [InlineData(QuotaSettlement.Released, ReceiptStatus.Queued)]
    [InlineData(QuotaSettlement.Completed, ReceiptStatus.Failed)]
    [InlineData(QuotaSettlement.Uncertain, ReceiptStatus.Failed)]
    public async Task A_run_that_settled_its_page_before_it_stopped_is_judged_by_that_settlement(
        QuotaSettlement settlement,
        ReceiptStatus expected)
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var receipt = await world.UploadAsync(user).ConfigureAwait(true);

        var page = await world.StrandAsync(receipt, user).ConfigureAwait(true);

        await world.SettleAsync(page, settlement).ConfigureAwait(true);

        world.Clock.Advance(PipelineWorld.StuckAfter + TimeSpan.FromMinutes(1));

        var recovered = await world.RecoverAsync().ConfigureAwait(true);

        Assert.Equal(1, recovered.Count);
        Assert.Equal(expected is ReceiptStatus.Queued ? 1 : 0, recovered.Requeued);

        var judged = await world.ReceiptAsync(receipt).ConfigureAwait(true);

        Assert.Equal(expected, judged.Status);

        Assert.Equal(
            settlement switch
            {
                QuotaSettlement.Released => QuotaReservationStatus.Released,
                QuotaSettlement.Completed => QuotaReservationStatus.Completed,
                _ => QuotaReservationStatus.Uncertain,
            },
            await world.PageAsync(receipt).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_recovered_receipt_goes_back_through_the_pipeline_on_a_page_of_its_own()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var receipt = await world.UploadAsync(user).ConfigureAwait(true);

        var page = await world.StrandAsync(receipt, user).ConfigureAwait(true);

        await world.SettleAsync(page, QuotaSettlement.Released).ConfigureAwait(true);

        world.Clock.Advance(PipelineWorld.StuckAfter + TimeSpan.FromMinutes(1));

        Assert.Equal(1, (await world.RecoverAsync().ConfigureAwait(true)).Requeued);

        var pass = Assert.Single(await world.DrainAsync().ConfigureAwait(true));

        Assert.Equal(receipt, pass.Id);

        var read = await world.ReceiptAsync(receipt).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.NeedsReview, read.Status);
        Assert.Equal(2, read.ProcessingAttemptCount);

        Assert.Equal(QuotaReservationStatus.Completed, await world.PageAsync(receipt).ConfigureAwait(true));

        var ledger = await world.LedgerAsync(user).ConfigureAwait(true);

        Assert.Equal(2, ledger.Reservations);
        Assert.Equal(1, ledger.Period?.CompletedPages);
        Assert.Equal(0, ledger.Period?.ReservedPages);
    }

    [RequiresSqlServerFact]
    public async Task A_claim_younger_than_the_timeout_is_left_alone()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var receipt = await world.UploadAsync(user).ConfigureAwait(true);

        await world.StrandAsync(receipt, user).ConfigureAwait(true);

        world.Clock.Advance(PipelineWorld.StuckAfter - TimeSpan.FromMinutes(1));

        var recovered = await world.RecoverAsync().ConfigureAwait(true);

        Assert.Equal(0, recovered.Count);

        var untouched = await world.ReceiptAsync(receipt).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.Processing, untouched.Status);
        Assert.Equal(QuotaReservationStatus.Reserved, await world.PageAsync(receipt).ConfigureAwait(true));
    }

    private Task<PipelineWorld> NewWorldAsync() =>
        PipelineWorld.CreateAsync(_database, monthlyPageLimit: 500, defaultUserMonthlyPages: 500);
}
