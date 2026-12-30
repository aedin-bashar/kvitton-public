using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Tests.Database;

namespace Kvitton.Infrastructure.Tests.Pipeline;

[Collection(SqlServerCollection.Name)]
public class PageSettlementPipelineTests
{
    private readonly SqlServerDatabase _database;

    public PageSettlementPipelineTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerTheory]
    [InlineData(
        ReceiptAnalysisOutcome.Succeeded,
        QuotaReservationStatus.Completed,
        ReceiptStatus.NeedsReview,
        ProcessingAttemptOutcome.Succeeded)]
    [InlineData(
        ReceiptAnalysisOutcome.QuotaExhausted,
        QuotaReservationStatus.Released,
        ReceiptStatus.WaitingForQuota,
        ProcessingAttemptOutcome.QuotaExhausted)]
    [InlineData(
        ReceiptAnalysisOutcome.Throttled,
        QuotaReservationStatus.Released,
        ReceiptStatus.WaitingForQuota,
        ProcessingAttemptOutcome.Throttled)]
    [InlineData(
        ReceiptAnalysisOutcome.Unreadable,
        QuotaReservationStatus.Completed,
        ReceiptStatus.Failed,
        ProcessingAttemptOutcome.Unreadable)]
    [InlineData(
        ReceiptAnalysisOutcome.ProviderError,
        QuotaReservationStatus.Uncertain,
        ReceiptStatus.Failed,
        ProcessingAttemptOutcome.ProviderError)]
    public async Task What_the_provider_answered_decides_what_becomes_of_the_page(
        ReceiptAnalysisOutcome answer,
        QuotaReservationStatus page,
        ReceiptStatus status,
        ProcessingAttemptOutcome recorded)
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var receipt = await world.UploadAsync(user).ConfigureAwait(true);

        world.Analyzer.Answer(receipt, Answering(answer));

        await world.ProcessAsync(receipt, user).ConfigureAwait(true);

        Assert.Equal(status, (await world.ReceiptAsync(receipt).ConfigureAwait(true)).Status);
        Assert.Equal(page, await world.PageAsync(receipt).ConfigureAwait(true));

        var attempt = Assert.Single(await world.AttemptsAsync(receipt).ConfigureAwait(true));

        Assert.Equal(recorded, attempt.Outcome);
        Assert.Equal(1, attempt.AttemptNumber);

        var ledger = await world.LedgerAsync(user).ConfigureAwait(true);

        var spent = page is QuotaReservationStatus.Released ? 0 : 1;

        Assert.Equal(spent, ledger.Period?.CompletedPages);
        Assert.Equal(0, ledger.Period?.ReservedPages);
        Assert.Equal(spent, ledger.Usage?.PagesUsed);
        Assert.Equal(0, ledger.Usage?.PagesReserved);
        Assert.Equal(1, ledger.Reservations);
    }

    [RequiresSqlServerFact]
    public async Task A_provider_that_threw_leaves_the_page_uncertain_and_the_reason_in_the_row()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var receipt = await world.UploadAsync(user).ConfigureAwait(true);

        world.Analyzer.Throw(receipt);

        await world.ProcessAsync(receipt, user).ConfigureAwait(true);

        var failed = await world.ReceiptAsync(receipt).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.Failed, failed.Status);
        Assert.Equal(ReceiptFailureReason.InternalError, failed.FailureReason);

        Assert.Equal(QuotaReservationStatus.Uncertain, await world.PageAsync(receipt).ConfigureAwait(true));

        var ledger = await world.LedgerAsync(user).ConfigureAwait(true);

        Assert.Equal(1, ledger.Period?.CompletedPages);
        Assert.Equal(0, ledger.Period?.ReservedPages);

        var attempt = Assert.Single(await world.AttemptsAsync(receipt).ConfigureAwait(true));

        Assert.Equal(ProcessingAttemptOutcome.InternalError, attempt.Outcome);
        Assert.NotNull(attempt.ErrorDetail);
        Assert.Contains("the provider adapter is broken", attempt.ErrorDetail, StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_image_releases_its_page_because_nothing_was_sent()
    {
        await using var world = await NewWorldAsync().ConfigureAwait(true);
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var receipt = await world.UploadAsync(user, withImage: false).ConfigureAwait(true);

        await world.ProcessAsync(receipt, user).ConfigureAwait(true);

        var failed = await world.ReceiptAsync(receipt).ConfigureAwait(true);

        Assert.Equal(ReceiptStatus.Failed, failed.Status);
        Assert.Equal(ReceiptFailureReason.InternalError, failed.FailureReason);

        Assert.Empty(world.Analyzer.Asked);
        Assert.Equal(QuotaReservationStatus.Released, await world.PageAsync(receipt).ConfigureAwait(true));

        var ledger = await world.LedgerAsync(user).ConfigureAwait(true);

        Assert.Equal(0, ledger.Period?.CompletedPages);
        Assert.Equal(0, ledger.Period?.ReservedPages);
        Assert.Equal(0, ledger.Usage?.PagesUsed);
        Assert.Equal(0, ledger.Usage?.PagesReserved);
        Assert.Equal(1, ledger.Reservations);
    }

    private static ReceiptAnalysisResult Answering(ReceiptAnalysisOutcome outcome) => outcome switch
    {
        ReceiptAnalysisOutcome.Succeeded => ReceiptAnalysisResult.Succeeded(new ExtractedReceipt()),
        ReceiptAnalysisOutcome.QuotaExhausted => ReceiptAnalysisResult.QuotaExhausted(),
        ReceiptAnalysisOutcome.Throttled => ReceiptAnalysisResult.Throttled(),
        ReceiptAnalysisOutcome.Unreadable => ReceiptAnalysisResult.Unreadable(),
        _ => ReceiptAnalysisResult.ProviderError(),
    };

    private Task<PipelineWorld> NewWorldAsync() =>
        PipelineWorld.CreateAsync(_database, monthlyPageLimit: 500, defaultUserMonthlyPages: 500);
}
