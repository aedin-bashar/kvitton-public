using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Merchants;
using Kvitton.Application.Quotas;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Categories;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class ProcessReceiptTests
{
    private static readonly Guid Owner = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000cd01");

    private static readonly Guid Stranger = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000cd02");

    private static readonly DateTimeOffset Now =
        new(2026, 8, 6, 9, 30, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset NextRenewal =
        new(2026, 9, 1, 0, 15, 0, TimeSpan.Zero);

    private const int ParkBatchSize = 100;

    [Fact]
    public async Task A_receipt_that_does_not_exist_is_not_found()
    {
        var world = new World();

        var result = await world.ProcessAsync(ReceiptId.New());

        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Empty(world.Quota.Reservations);
    }

    [Fact]
    public async Task Another_accounts_receipt_is_not_found_and_costs_no_page()
    {
        var world = new World();

        var receipt = world.Queued(owner: Stranger);

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Empty(world.Quota.Reservations);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public async Task A_receipt_that_is_not_queued_is_left_alone(ReceiptStatus status)
    {
        var world = new World();

        var receipt = world.At(status);

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptProcessingOutcome.NotProcessable, result.Value.Outcome);
        Assert.Equal(status, result.Value.Status);

        Assert.Empty(world.Quota.Reservations);
        Assert.Empty(world.Analyzer.Requests);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Equal(status, receipt.Status);
    }

    [Fact]
    public async Task The_page_is_reserved_before_the_receipt_is_claimed()
    {
        var world = new World();

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal("reserve", world.Journal[0]);
        Assert.Equal("save", world.Journal[1]);

        Assert.Equal(ReceiptStatus.Processing, world.UnitOfWork.StatusAtEachSave[0]);
    }

    [Fact]
    public async Task The_page_is_charged_to_the_receipts_own_owner_one_page_at_a_time()
    {
        var world = new World();

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        var reservation = Assert.Single(world.Quota.Reservations);

        Assert.Equal(receipt.Id, reservation.ReceiptId);
        Assert.Equal(Owner, reservation.UserId);

        Assert.Equal(1, reservation.Pages);
        Assert.Equal(Now, reservation.NowUtc);
    }

    [Fact]
    public async Task Claiming_records_the_attempt_on_the_receipt()
    {
        var world = new World();

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal(1, receipt.ProcessingAttemptCount);
        Assert.Equal(Now, receipt.LastProcessingAttemptAtUtc);
    }

    [Fact]
    public async Task A_month_with_no_pages_left_parks_the_receipt_without_sending_it()
    {
        var world = new World(
            quota: FakeQuotaReservationService.Refusing(
                QuotaReservationOutcome.GlobalQuotaExhausted));

        var receipt = world.Queued();

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptProcessingOutcome.Waiting, result.Value.Outcome);
        Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, result.Value.WaitingReason);

        Assert.Equal(ReceiptStatus.WaitingForQuota, receipt.Status);
        Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, receipt.WaitingReason);
        Assert.Null(receipt.FailureReason);

        Assert.Empty(world.Images.Opened);
        Assert.Empty(world.Analyzer.Requests);
    }

    [Fact]
    public async Task A_user_who_has_used_their_allowance_gets_the_other_reason()
    {
        var world = new World(
            quota: FakeQuotaReservationService.Refusing(QuotaReservationOutcome.UserCapReached));

        var receipt = world.Queued();

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptWaitingReason.UserMonthlyCapReached, result.Value.WaitingReason);
        Assert.Equal(ReceiptWaitingReason.UserMonthlyCapReached, receipt.WaitingReason);
    }

    [Fact]
    public async Task A_waiting_receipt_is_stamped_with_the_next_renewal()
    {
        var world = new World(
            quota: FakeQuotaReservationService.Refusing(
                QuotaReservationOutcome.GlobalQuotaExhausted));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal(NextRenewal, receipt.NextAutomaticRetryAtUtc);

        Assert.Equal(Now, receipt.WaitingSinceUtc);
    }

    [Fact]
    public async Task A_refused_reservation_is_not_settled()
    {
        var world = new World(
            quota: FakeQuotaReservationService.Refusing(
                QuotaReservationOutcome.GlobalQuotaExhausted));

        await world.ProcessAsync(world.Queued().Id);

        Assert.Empty(world.Quota.Settlements);
    }

    [Fact]
    public async Task A_contended_ledger_leaves_the_receipt_queued()
    {
        var world = new World(
            quota: FakeQuotaReservationService.Refusing(QuotaReservationOutcome.Contended));

        var receipt = world.Queued();

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptProcessingOutcome.Contended, result.Value.Outcome);
        Assert.Equal(ReceiptStatus.Queued, result.Value.Status);

        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
        Assert.Null(receipt.WaitingReason);
        Assert.Null(receipt.WaitingSinceUtc);

        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.Analyzer.Requests);
        Assert.Empty(world.Quota.Settlements);
    }

    [Fact]
    public async Task The_image_is_opened_as_the_receipts_own_owner()
    {
        var world = new World();

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal((receipt.Id, Owner), Assert.Single(world.Images.Opened));
    }

    [Fact]
    public async Task The_provider_is_given_the_receipt_and_what_the_bytes_are()
    {
        var world = new World();

        var receipt = world.Queued(contentType: "image/png");

        await world.ProcessAsync(receipt.Id);

        var request = Assert.Single(world.Analyzer.Requests);

        Assert.Equal(receipt.Id, request.ReceiptId);
        Assert.Equal("image/png", request.ContentType);
        Assert.Same(Assert.Single(world.Images.Handed), request.Content);
    }

    [Fact]
    public async Task The_image_stream_is_closed_by_the_handler_that_opened_it()
    {
        var world = new World();

        await world.ProcessAsync(world.Queued().Id);

        Assert.False(Assert.Single(world.Images.Handed).CanRead);
    }

    [Fact]
    public async Task A_receipt_whose_image_is_missing_fails_internally_and_gives_the_page_back()
    {
        var world = new World();

        var receipt = world.Queued(withImage: false);

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptProcessingOutcome.Failed, result.Value.Outcome);
        Assert.Equal(ReceiptFailureReason.InternalError, result.Value.FailureReason);
        Assert.Equal(ReceiptFailureReason.InternalError, receipt.FailureReason);

        Assert.Empty(world.Analyzer.Requests);

        Assert.Equal(QuotaSettlement.Released, Assert.Single(world.Quota.Settlements).Settlement);
    }

    [Fact]
    public async Task A_successful_reading_is_automatically_saved_without_fabricating_user_review()
    {
        var world = new World();

        var receipt = world.Queued();

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptProcessingOutcome.Extracted, result.Value.Outcome);
        Assert.Equal(ReceiptStatus.NeedsReview, result.Value.Status);
        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
        Assert.Null(receipt.ConfirmedAtUtc);
        Assert.False(receipt.AnalysisProtectedByUser);
        Assert.Null(receipt.WaitingReason);
        Assert.Null(receipt.FailureReason);
    }

    [Fact]
    public async Task A_reading_with_nothing_in_it_is_still_a_receipt_that_was_read()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(
                ReceiptAnalysisResult.Succeeded(new ExtractedReceipt())));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
    }

    [Fact]
    public async Task A_reading_that_succeeded_spends_the_page()
    {
        var world = new World();

        await world.ProcessAsync(world.Queued().Id);

        var settlement = Assert.Single(world.Quota.Settlements);

        Assert.Equal(world.Quota.ReservationId, settlement.ReservationId);
        Assert.Equal(QuotaSettlement.Completed, settlement.Settlement);
        Assert.Equal(Now, settlement.NowUtc);
    }

    [Fact]
    public async Task The_page_is_settled_before_the_receipt_is_moved()
    {
        var world = new World();

        await world.ProcessAsync(world.Queued().Id);

        Assert.Equal(["reserve", "save", "settle", "save"], world.Journal);
    }

    [Fact]
    public async Task A_provider_that_reports_exhaustion_parks_the_receipt_and_returns_the_page()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        var receipt = world.Queued();

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptProcessingOutcome.Waiting, result.Value.Outcome);
        Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, receipt.WaitingReason);
        Assert.Equal(NextRenewal, receipt.NextAutomaticRetryAtUtc);

        Assert.Equal(QuotaSettlement.Released, Assert.Single(world.Quota.Settlements).Settlement);
    }

    [Fact]
    public async Task A_provider_that_reports_exhaustion_closes_the_month_the_page_came_from()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        await world.ProcessAsync(world.Queued().Id);

        var closed = Assert.Single(world.Exhaustion.Closed);

        Assert.Equal(FakeQuotaReservationService.PeriodKey, closed.PeriodKey);
        Assert.Equal(Now, closed.NowUtc);
    }

    [Fact]
    public async Task The_month_is_closed_before_the_page_is_given_back()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        await world.ProcessAsync(world.Queued().Id);

        Assert.Equal(["reserve", "save", "close", "settle", "save"], world.Journal);
    }

    [Fact]
    public async Task The_rest_of_the_queue_is_parked_without_being_sent()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        var refused = world.Queued();
        var behind = new[] { world.Queued(), world.Queued(owner: Stranger) };

        await world.ProcessAsync(refused.Id);

        foreach (var receipt in behind)
        {
            Assert.Equal(ReceiptStatus.WaitingForQuota, receipt.Status);

            Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, receipt.WaitingReason);
            Assert.Equal(NextRenewal, receipt.NextAutomaticRetryAtUtc);
            Assert.Equal(Now, receipt.WaitingSinceUtc);
        }

        Assert.Single(world.Quota.Reservations);
        Assert.Single(world.Analyzer.Requests);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public async Task The_sweep_leaves_everything_that_is_not_queued_alone(ReceiptStatus status)
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        var refused = world.Queued();
        var bystander = world.At(status);

        await world.ProcessAsync(refused.Id);

        Assert.Equal(status, bystander.Status);
    }

    [Fact]
    public async Task A_queue_longer_than_the_batch_is_swept_until_it_comes_back_short()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        var refused = world.Queued();

        for (var index = 0; index < ParkBatchSize; index++)
        {
            world.Queued();
        }

        var result = await world.ProcessAsync(refused.Id);

        Assert.Equal([ParkBatchSize, ParkBatchSize], world.Sweeps);

        Assert.Equal(ParkBatchSize, result.Value.QueuedReceiptsParked);
        Assert.DoesNotContain(
            world.Receipts.Added,
            receipt => receipt.Status is ReceiptStatus.Queued);
    }

    [Fact]
    public async Task A_short_batch_ends_the_sweep_without_a_second_read()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        var refused = world.Queued();

        world.Queued();
        world.Queued();

        var result = await world.ProcessAsync(refused.Id);

        Assert.Equal([ParkBatchSize], world.Sweeps);
        Assert.Equal(2, result.Value.QueuedReceiptsParked);
    }

    [Fact]
    public async Task The_refused_receipt_is_parked_before_the_sweep_runs()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        var refused = world.Queued();
        var behind = world.Queued();

        ReceiptStatus? refusedAtSweep = null;

        world.Receipts.OnQueueSweep = () => refusedAtSweep ??= refused.Status;

        await world.ProcessAsync(refused.Id);

        Assert.Equal(ReceiptStatus.WaitingForQuota, refusedAtSweep);
        Assert.Equal(ReceiptStatus.WaitingForQuota, behind.Status);
    }

    [Fact]
    public async Task Nothing_but_the_provider_refusal_reports_a_parked_queue()
    {
        var world = new World(
            quota: FakeQuotaReservationService.Refusing(
                QuotaReservationOutcome.GlobalQuotaExhausted));

        var receipt = world.Queued();

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptProcessingOutcome.Waiting, result.Value.Outcome);
        Assert.Equal(0, result.Value.QueuedReceiptsParked);
    }

    [Theory]
    [InlineData(QuotaReservationOutcome.GlobalQuotaExhausted)]
    [InlineData(QuotaReservationOutcome.UserCapReached)]
    [InlineData(QuotaReservationOutcome.Contended)]
    public async Task A_ledger_that_ran_out_closes_no_month_and_sweeps_no_queue(
        QuotaReservationOutcome refusal)
    {
        var world = new World(quota: FakeQuotaReservationService.Refusing(refusal));

        var receipt = world.Queued();
        var behind = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Empty(world.Exhaustion.Closed);
        Assert.Empty(world.Sweeps);
        Assert.Equal(ReceiptStatus.Queued, behind.Status);
    }

    [Fact]
    public async Task A_throttled_reading_closes_no_month_and_sweeps_no_queue()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.Throttled()));

        var receipt = world.Queued();
        var behind = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Empty(world.Exhaustion.Closed);
        Assert.Empty(world.Sweeps);
        Assert.Equal(ReceiptStatus.Queued, behind.Status);
    }

    [Fact]
    public async Task A_month_that_cannot_be_closed_settles_nothing_and_moves_nothing()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        world.Exhaustion.Throws = true;

        var receipt = world.Queued();
        var behind = world.Queued();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => world.ProcessAsync(receipt.Id));

        Assert.Equal(ReceiptStatus.Processing, receipt.Status);
        Assert.Equal(ReceiptStatus.Queued, behind.Status);
        Assert.Empty(world.Sweeps);

        Assert.Equal(QuotaSettlement.Uncertain, Assert.Single(world.Quota.Settlements).Settlement);
    }

    [Fact]
    public async Task One_refusal_is_one_instant_and_one_retry_date_for_everything_it_parks()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        var refused = world.Queued();
        var behind = world.Queued();

        await world.ProcessAsync(refused.Id);

        Assert.Equal(refused.WaitingSinceUtc, behind.WaitingSinceUtc);
        Assert.Equal(refused.NextAutomaticRetryAtUtc, behind.NextAutomaticRetryAtUtc);
        Assert.Equal(Now, world.Exhaustion.Closed[0].NowUtc);
    }

    [Fact]
    public async Task The_cancellation_token_reaches_the_month_close_and_the_sweep()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.QuotaExhausted()));

        using var cancellation = new CancellationTokenSource();

        var refused = world.Queued();

        world.Queued();

        await world.ProcessAsync(refused.Id, cancellation.Token);

        Assert.Equal(cancellation.Token, world.Exhaustion.LastToken);
        Assert.Equal(cancellation.Token, world.Receipts.LastSweepToken);
    }

    [Fact]
    public async Task A_throttled_reading_waits_on_the_provider_with_no_date_to_offer()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.Throttled()));

        var receipt = world.Queued();

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptProcessingOutcome.Waiting, result.Value.Outcome);
        Assert.Equal(ReceiptWaitingReason.ProviderUnavailable, receipt.WaitingReason);
        Assert.Null(receipt.NextAutomaticRetryAtUtc);

        Assert.Equal(QuotaSettlement.Released, Assert.Single(world.Quota.Settlements).Settlement);
    }

    [Fact]
    public async Task An_unreadable_image_fails_the_receipt_and_the_page_is_spent()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.Unreadable()));

        var receipt = world.Queued();

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptFailureReason.UnreadableImage, result.Value.FailureReason);
        Assert.Equal(ReceiptStatus.Failed, receipt.Status);
        Assert.Equal(QuotaSettlement.Completed, Assert.Single(world.Quota.Settlements).Settlement);
    }

    [Fact]
    public async Task A_provider_error_fails_the_receipt_and_the_page_counts_as_spent()
    {
        var world = new World(
            analyzer: StubReceiptAnalyzer.Answering(ReceiptAnalysisResult.ProviderError()));

        var receipt = world.Queued();

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptFailureReason.ProviderError, result.Value.FailureReason);
        Assert.Equal(ReceiptStatus.Failed, receipt.Status);
        Assert.Equal(QuotaSettlement.Uncertain, Assert.Single(world.Quota.Settlements).Settlement);
    }

    [Theory]
    [InlineData(ReceiptAnalysisOutcome.QuotaExhausted)]
    [InlineData(ReceiptAnalysisOutcome.Throttled)]
    public async Task Nothing_about_quota_ever_reaches_the_failed_status(
        ReceiptAnalysisOutcome outcome)
    {
        var refusal = outcome is ReceiptAnalysisOutcome.QuotaExhausted
            ? ReceiptAnalysisResult.QuotaExhausted()
            : ReceiptAnalysisResult.Throttled();

        var world = new World(analyzer: StubReceiptAnalyzer.Answering(refusal));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptStatus.WaitingForQuota, receipt.Status);
        Assert.Null(receipt.FailureReason);
    }

    [Fact]
    public async Task An_analyzer_that_throws_is_a_bug_in_kvitton_not_an_answer()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Throwing());

        var receipt = world.Queued();

        var result = await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptFailureReason.InternalError, result.Value.FailureReason);
        Assert.Equal(ReceiptStatus.Failed, receipt.Status);

        Assert.Equal(QuotaSettlement.Uncertain, Assert.Single(world.Quota.Settlements).Settlement);
    }

    [Fact]
    public async Task Cancellation_is_not_a_failed_receipt_and_settles_nothing()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Cancelling());

        var receipt = world.Queued();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => world.ProcessAsync(receipt.Id));

        Assert.Equal(ReceiptStatus.Processing, receipt.Status);
        Assert.Null(receipt.FailureReason);
        Assert.Empty(world.Quota.Settlements);
    }

    [Fact]
    public async Task A_settlement_that_throws_leaves_the_receipt_processing_and_rethrows()
    {
        var world = new World();

        world.Quota.SettlementThrows = true;

        var receipt = world.Queued();

        await Assert.ThrowsAsync<InvalidOperationException>(() => world.ProcessAsync(receipt.Id));

        Assert.Equal(ReceiptStatus.Processing, receipt.Status);
    }

    [Fact]
    public async Task A_run_that_read_a_receipt_writes_one_line_of_the_processing_log()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(new ExtractedReceipt(), "azure-op-8821")));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        var attempt = Assert.Single(world.Attempts.Added);

        Assert.Equal(receipt.Id, attempt.ReceiptId);
        Assert.Equal(1, attempt.AttemptNumber);
        Assert.Equal(ProcessingAttemptOutcome.Succeeded, attempt.Outcome);
        Assert.Equal(Now, attempt.StartedAtUtc);
        Assert.Equal(Now, attempt.FinishedAtUtc);

        Assert.Equal(world.Quota.ReservationId, attempt.QuotaReservationId);

        Assert.Equal("azure-op-8821", attempt.ProviderOperationId);
        Assert.Null(attempt.ErrorCode);
        Assert.Null(attempt.ErrorDetail);
    }

    [Theory]
    [InlineData(ReceiptAnalysisOutcome.QuotaExhausted, ProcessingAttemptOutcome.QuotaExhausted)]
    [InlineData(ReceiptAnalysisOutcome.Throttled, ProcessingAttemptOutcome.Throttled)]
    [InlineData(ReceiptAnalysisOutcome.Unreadable, ProcessingAttemptOutcome.Unreadable)]
    [InlineData(ReceiptAnalysisOutcome.ProviderError, ProcessingAttemptOutcome.ProviderError)]
    public async Task What_the_provider_answered_is_what_the_log_records(
        ReceiptAnalysisOutcome answer,
        ProcessingAttemptOutcome recorded)
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(Refusal(answer)));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        var attempt = Assert.Single(world.Attempts.Added);

        Assert.Equal(recorded, attempt.Outcome);

        Assert.Equal("provider-code", attempt.ErrorCode);
        Assert.Equal("the provider explained itself", attempt.ErrorDetail);
        Assert.Equal("azure-op-1", attempt.ProviderOperationId);
    }

    [Theory]
    [InlineData(QuotaReservationOutcome.GlobalQuotaExhausted)]
    [InlineData(QuotaReservationOutcome.UserCapReached)]
    [InlineData(QuotaReservationOutcome.Contended)]
    public async Task A_run_that_never_claimed_the_receipt_writes_no_line(
        QuotaReservationOutcome refusal)
    {
        var world = new World(quota: FakeQuotaReservationService.Refusing(refusal));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Empty(world.Attempts.Added);
    }

    [Fact]
    public async Task A_receipt_somebody_else_had_already_moved_writes_no_line()
    {
        var world = new World();

        var receipt = world.At(ReceiptStatus.NeedsReview);

        await world.ProcessAsync(receipt.Id);

        Assert.Empty(world.Attempts.Added);
    }

    [Fact]
    public async Task The_line_is_in_the_same_commit_as_the_status_change_it_explains()
    {
        var world = new World();

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal([0, 1], world.UnitOfWork.AttemptsStagedAtEachSave);
    }

    [Fact]
    public async Task Nothing_is_staged_while_the_ledger_is_being_settled()
    {
        var world = new World();

        var stagedWhenTheLedgerWasSettled = -1;

        world.Quota.OnSettle = () => stagedWhenTheLedgerWasSettled = world.Attempts.Added.Count;

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal(0, stagedWhenTheLedgerWasSettled);
        Assert.Single(world.Attempts.Added);
    }

    [Fact]
    public async Task An_analyzer_that_threw_leaves_its_own_words_in_the_log()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Throwing());

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        var attempt = Assert.Single(world.Attempts.Added);

        Assert.Equal(ProcessingAttemptOutcome.InternalError, attempt.Outcome);
        Assert.Equal(nameof(InvalidOperationException), attempt.ErrorCode);
        Assert.Equal("the provider adapter is broken", attempt.ErrorDetail);

        Assert.Null(attempt.ProviderOperationId);
    }

    [Fact]
    public async Task A_receipt_with_no_image_says_so_in_the_log()
    {
        var world = new World();

        var receipt = world.Queued(withImage: false);

        await world.ProcessAsync(receipt.Id);

        var attempt = Assert.Single(world.Attempts.Added);

        Assert.Equal(ProcessingAttemptOutcome.InternalError, attempt.Outcome);
        Assert.Equal("kvitton.image_missing", attempt.ErrorCode);
        Assert.Empty(world.Analyzer.Requests);
    }

    [Fact]
    public async Task A_card_number_in_a_providers_message_never_reaches_the_log()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.ProviderError(
                errorCode: "InvalidRequest",
                errorDetail: "Could not read the line for card 4111 1111 1111 1111.")));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        var attempt = Assert.Single(world.Attempts.Added);

        Assert.DoesNotContain("4111", attempt.ErrorDetail!, StringComparison.Ordinal);
        Assert.Contains("Could not read the line for card", attempt.ErrorDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_line_is_numbered_by_the_receipts_own_count_of_claims()
    {
        var world = new World();

        var receipt = world.At(ReceiptStatus.Failed);

        receipt.Retry(Now);

        await world.ProcessAsync(receipt.Id);

        Assert.Equal(2, Assert.Single(world.Attempts.Added).AttemptNumber);
        Assert.Equal(2, receipt.ProcessingAttemptCount);
    }

    [Fact]
    public async Task The_duration_is_the_time_the_run_actually_took()
    {
        var world = new World();

        world.Analyzer.OnAnalyze = () => world.Clock.UtcNow = Now.AddMilliseconds(2400);

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        var attempt = Assert.Single(world.Attempts.Added);

        Assert.Equal(Now, attempt.StartedAtUtc);
        Assert.Equal(Now.AddMilliseconds(2400), attempt.FinishedAtUtc);
        Assert.Equal(2400, attempt.DurationMs);

        Assert.Equal(attempt.FinishedAtUtc, Assert.Single(world.Quota.Settlements).NowUtc);
    }

    [Fact]
    public async Task The_log_and_the_receipt_agree_about_when_the_claim_happened()
    {
        var world = new World();

        var journal = world.UnitOfWork.OnSave;

        world.UnitOfWork.OnSave = () =>
        {
            journal?.Invoke();
            world.Clock.UtcNow = world.Clock.UtcNow.AddMilliseconds(700);
        };

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        var attempt = Assert.Single(world.Attempts.Added);

        Assert.Equal(Now, attempt.StartedAtUtc);
        Assert.Equal(Now, receipt.LastProcessingAttemptAtUtc);
    }

    private static ReceiptAnalysisResult Refusal(ReceiptAnalysisOutcome outcome) => outcome switch
    {
        ReceiptAnalysisOutcome.QuotaExhausted =>
            ReceiptAnalysisResult.QuotaExhausted("provider-code", "the provider explained itself", "azure-op-1"),
        ReceiptAnalysisOutcome.Throttled =>
            ReceiptAnalysisResult.Throttled("provider-code", "the provider explained itself", "azure-op-1"),
        ReceiptAnalysisOutcome.Unreadable =>
            ReceiptAnalysisResult.Unreadable("provider-code", "the provider explained itself", "azure-op-1"),
        _ =>
            ReceiptAnalysisResult.ProviderError("provider-code", "the provider explained itself", "azure-op-1"),
    };

    [Fact]
    public async Task The_cancellation_token_reaches_every_call_the_run_makes()
    {
        var world = new World();

        using var cancellation = new CancellationTokenSource();

        await world.ProcessAsync(world.Queued().Id, cancellation.Token);

        Assert.Equal(cancellation.Token, world.Quota.LastReserveToken);
        Assert.Equal(cancellation.Token, world.Quota.LastSettleToken);
        Assert.Equal(cancellation.Token, world.Images.LastOpenToken);
        Assert.Equal(cancellation.Token, world.Analyzer.LastToken);
        Assert.Equal(cancellation.Token, world.UnitOfWork.LastToken);
    }

    [Fact]
    public async Task A_command_with_no_owner_is_refused_by_the_validator()
    {
        var world = new World();

        var result = await world.SendAsync(new ProcessReceipt(Guid.Empty, ReceiptId.New()));

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Quota.Reservations);
    }

    [Fact]
    public async Task A_reading_that_worked_is_stored_on_the_receipt()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(Willys())));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal("WILLY:S", receipt.Merchant!.Value.Value);
        Assert.Equal(0.971m, receipt.Merchant.Confidence);
        Assert.Equal(new DateOnly(2026, 7, 25), receipt.TransactionDate!.Value);
        Assert.Equal(Money.From(53.41m, "SEK"), receipt.Total!.Value);
        Assert.Equal(Money.From(3.03m, "SEK"), receipt.TotalTax!.Value);
        Assert.Equal("SEK", receipt.CurrencyCode);

        var line = Assert.Single(receipt.Items);

        Assert.Equal("BANAN", line.Description);
        Assert.Equal(14.90m, line.TotalPrice);
        Assert.False(line.WasUserCorrected);
    }

    [Fact]
    public async Task The_receipt_is_carrying_the_reading_by_the_time_it_reaches_review()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(Willys())));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
        Assert.NotNull(receipt.Total);
    }

    [Fact]
    public async Task A_reading_with_no_fields_leaves_the_receipt_empty_and_still_ready_for_review()
    {
        var world = new World();

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
        Assert.Null(receipt.Total);
        Assert.Empty(receipt.Items);
    }

    [Fact]
    public async Task A_refusal_stores_no_reading()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Unreadable("photograph of a wall")));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Equal(ReceiptStatus.Failed, receipt.Status);
        Assert.Null(receipt.Merchant);
        Assert.Null(receipt.Total);
        Assert.Empty(receipt.Items);
    }

    [Fact]
    public async Task A_receipt_is_filed_under_the_shop_it_names()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(Willys())));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        var merchant = Assert.Single(world.Merchants.Added);

        Assert.Equal("WILLY:S", merchant.CanonicalName);
        Assert.Equal(merchant.Id, receipt.MerchantId);
    }

    [Fact]
    public async Task A_new_shop_is_created_and_queued_for_geocoding()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(Willys())));

        await world.ProcessAsync(world.Queued().Id);

        var merchant = Assert.Single(world.Merchants.Added);

        Assert.Equal(MerchantGeocodeStatus.NotAttempted, merchant.GeocodeStatus);
    }

    [Fact]
    public async Task The_shop_s_address_comes_off_the_reading()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(Willys() with
            {
                MerchantAddress = new ExtractedMerchantAddress(
                    "Katrinelundsvägen 5",
                    "212 45",
                    "Malmö",
                    "SWE",
                    0.949m),
            })));

        await world.ProcessAsync(world.Queued().Id);

        var merchant = Assert.Single(world.Merchants.Added);

        Assert.Equal("Katrinelundsvägen 5", merchant.Address);
        Assert.Equal("Malmö", merchant.City);
        Assert.Equal("SE", merchant.Country!.Value);
    }

    [Fact]
    public async Task A_second_receipt_from_the_same_shop_is_filed_under_the_same_row()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(Willys())));

        var first = world.Queued();
        await world.ProcessAsync(first.Id);

        world.Clock.UtcNow = world.Clock.UtcNow.AddMinutes(5);

        var second = world.Queued();
        await world.ProcessAsync(second.Id);

        Assert.Single(world.Merchants.Added);
        Assert.Equal(first.MerchantId, second.MerchantId);
    }

    [Fact]
    public async Task A_receipt_whose_merchant_nobody_could_read_is_filed_under_nothing()
    {
        var world = new World();

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        Assert.Null(receipt.MerchantId);
        Assert.Empty(world.Merchants.Added);
        Assert.Empty(world.Merchants.LookedUp);
    }

    [Fact]
    public async Task A_refusal_resolves_no_merchant()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Unreadable("photograph of a wall")));

        await world.ProcessAsync(world.Queued().Id);

        Assert.Empty(world.Merchants.LookedUp);
    }

    [Fact]
    public async Task The_merchant_and_the_receipt_are_written_by_one_save()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(Willys())));

        await world.ProcessAsync(world.Queued().Id);

        Assert.Equal(["reserve", "save", "settle", "save"], world.Journal);
    }

    [Fact]
    public async Task Step_10_searches_for_duplicates_of_the_receipt_as_step_8_left_it()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(Willys())));

        var receipt = world.Queued();

        await world.ProcessAsync(receipt.Id);

        var search = world.Receipts.LastFuzzySearch;

        Assert.NotNull(search);
        Assert.Equal(receipt.Id, search.Excluding);
        Assert.Equal(receipt.UserId, search.UserId);
        Assert.Equal(receipt.MerchantId, search.MerchantId);
        Assert.Equal(receipt.TransactionDate?.Value, search.TransactionDate);
        Assert.Equal(receipt.Total?.Value, search.Total);
    }

    [Fact]
    public async Task A_duplicate_found_at_step_10_is_staged_into_the_same_save()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(Willys())));

        var receipt = world.Queued();
        var already = ReceiptId.New();

        world.Receipts.FuzzyCandidates.Add((
            receipt.UserId,
            new FuzzyDuplicateCandidate(already, new DateOnly(2026, 7, 25), 53.41m)));

        await world.ProcessAsync(receipt.Id);

        var flag = Assert.Single(world.DuplicateFlags.Added);

        Assert.Equal(receipt.Id, flag.ReceiptId);
        Assert.Equal(already, flag.MatchedReceiptId);
        Assert.Equal(DuplicateMatchKind.Fuzzy, flag.Kind);
        Assert.Equal(DuplicateResolution.Pending, flag.Resolution);

        Assert.Equal(["reserve", "save", "settle", "save"], world.Journal);
    }

    [Fact]
    public async Task A_duplicate_does_not_change_what_happens_to_the_receipt()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(Willys())));

        var receipt = world.Queued();

        world.Receipts.FuzzyCandidates.Add((
            receipt.UserId,
            new FuzzyDuplicateCandidate(ReceiptId.New(), new DateOnly(2026, 7, 25), 53.41m)));

        var result = await world.ProcessAsync(receipt.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
        Assert.Null(receipt.FailureReason);
    }

    [Fact]
    public async Task A_refusal_searches_for_no_duplicates()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Unreadable("photograph of a wall")));

        await world.ProcessAsync(world.Queued().Id);

        Assert.Null(world.Receipts.LastFuzzySearch);
        Assert.Empty(world.DuplicateFlags.Added);
    }

    private static ExtractedReceipt Willys() => new()
    {
        Merchant = ExtractedField<MerchantName>.Extracted(
            MerchantName.From("WILLY:S"),
            0.971m,
            "WILLY:S"),
        TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 7, 25), 0.983m),
        TransactionTime = ExtractedField<TimeOnly>.Extracted(new TimeOnly(11, 16), 0.955m),
        TotalTax = ExtractedField<Money>.Extracted(Money.From(3.03m, "SEK"), 0.965m),
        Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK"), 0.979m),
        Items =
        [
            new ExtractedLineItem
            {
                Description = "BANAN",
                Quantity = 1.24m,
                TotalPrice = Money.From(14.90m, "SEK"),
                Confidence = 0.94m,
            },
        ],
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reanalysis_reuses_the_stored_image_and_preserves_data_on_provider_failure(bool fail)
    {
        var analyzer = StubReceiptAnalyzer.Answering(fail ? ReceiptAnalysisResult.ProviderError()
            : ReceiptAnalysisResult.Succeeded(new ExtractedReceipt
            {
                AnalysisRevision = 10,
                HasAnalysisWarnings = true,
                Total = ExtractedField<Money>.Extracted(Money.From(175, "SEK"))
            }));
        var world = new World(analyzer: analyzer);
        var receipt = world.Queued();
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        { Total = ExtractedField<Money>.Extracted(Money.From(174, "SEK")) }, Now);
        receipt.RecordAnalysisMetadata(0, false, Now);
        receipt.CompleteExtraction(Now);
        Assert.True(receipt.RequestReanalysis(Now));
        analyzer.OnAnalyze = () =>
        {
            var request = Assert.Single(analyzer.Requests);
            Assert.Equal(receipt.Id, request.ReceiptId);
            Assert.Equal(10, request.MinimumAnalysisRevision);
            using var bytes = new MemoryStream();
            request.Content.CopyTo(bytes);
            Assert.Equal(new byte[] { 1, 2, 3 }, bytes.ToArray());
        };
        var result = await world.ProcessAsync(receipt.Id);
        Assert.True(result.IsSuccess);
        Assert.Single(world.Quota.Reservations);
        Assert.Single(world.Quota.Settlements);
        Assert.Equal(10, receipt.RequestedAnalysisRevision);
        Assert.Equal(fail ? 174m : 175m, receipt.Total!.Value.Amount);
        Assert.Equal(fail ? ReceiptStatus.Failed : ReceiptStatus.NeedsReview, receipt.Status);
        Assert.Equal(fail ? 0 : 10, receipt.AnalysisRevision);
    }

    [Fact]
    public async Task Reanalysis_with_no_quota_waits_without_sending_or_discarding_old_data()
    {
        var world = new World(quota: FakeQuotaReservationService.Refusing(QuotaReservationOutcome.UserCapReached));
        var receipt = world.Queued();
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        { Total = ExtractedField<Money>.Extracted(Money.From(174, "SEK")) }, Now);
        receipt.RecordAnalysisMetadata(0, false, Now);
        receipt.CompleteExtraction(Now);
        Assert.True(receipt.RequestReanalysis(Now));
        await world.ProcessAsync(receipt.Id);
        Assert.Equal(ReceiptStatus.WaitingForQuota, receipt.Status);
        Assert.Equal(174m, receipt.Total!.Value.Amount);
        Assert.Empty(world.Analyzer.Requests);
        Assert.False(receipt.Reanalysis.Eligible);
    }

    [Fact]
    public async Task An_outdated_or_fake_provider_cannot_replace_a_requested_newer_reading()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Succeeded(new ExtractedReceipt
            { Total = ExtractedField<Money>.Extracted(Money.From(999, "SEK")) })));
        var receipt = world.Queued();
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        { Total = ExtractedField<Money>.Extracted(Money.From(174, "SEK")) }, Now);
        receipt.RecordAnalysisMetadata(0, false, Now);
        receipt.CompleteExtraction(Now);
        Assert.True(receipt.RequestReanalysis(Now));
        await world.ProcessAsync(receipt.Id);
        Assert.Equal(174m, receipt.Total!.Value.Amount);
        Assert.Equal(ReceiptStatus.Failed, receipt.Status);
        Assert.Equal(ReceiptFailureReason.ProviderError, receipt.FailureReason);
        Assert.Equal(QuotaSettlement.Completed, Assert.Single(world.Quota.Settlements).Settlement);
    }

    [Fact]
    public async Task Provider_revision_wait_releases_quota_and_preserves_the_requested_reading()
    {
        var world = new World(analyzer: StubReceiptAnalyzer.Answering(
            ReceiptAnalysisResult.Throttled("documentai.revision_unavailable")));
        var receipt = world.Queued();
        receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        { Total = ExtractedField<Money>.Extracted(Money.From(174, "SEK")) }, Now);
        receipt.RecordAnalysisMetadata(0, false, Now);
        receipt.CompleteExtraction(Now);
        Assert.True(receipt.RequestReanalysis(Now));
        await world.ProcessAsync(receipt.Id);
        Assert.Equal(ReceiptStatus.WaitingForQuota, receipt.Status);
        Assert.Equal(ReceiptWaitingReason.ProviderUnavailable, receipt.WaitingReason);
        Assert.Equal(174m, receipt.Total!.Value.Amount);
        Assert.Equal(10, receipt.RequestedAnalysisRevision);
        Assert.Equal(QuotaSettlement.Released, Assert.Single(world.Quota.Settlements).Settlement);
        Assert.Equal(10, Assert.Single(world.Analyzer.Requests).MinimumAnalysisRevision);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World(
            FakeQuotaReservationService? quota = null,
            StubReceiptAnalyzer? analyzer = null)
        {
            Quota = quota ?? FakeQuotaReservationService.Granting();
            Analyzer = analyzer ?? StubReceiptAnalyzer.Reading();

            UnitOfWork = new FakeUnitOfWork(Receipts)
            {
                Images = Images,
                Attempts = Attempts,
                OnSave = () => Journal.Add("save"),
            };

            Quota.OnReserve = () => Journal.Add("reserve");
            Quota.OnSettle = () => Journal.Add("settle");
            Exhaustion.OnClose = () => Journal.Add("close");

            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IReceiptRepository>(Receipts);
            services.AddSingleton<IMerchantRepository>(Merchants);
            services.AddSingleton<ICategoryRuleRepository>(CategoryRules);
            services.AddSingleton<IReceiptImageStore>(Images);
            services.AddSingleton<IReceiptAnalyzer>(Analyzer);
            services.AddSingleton<IQuotaReservationService>(Quota);
            services.AddSingleton<IQuotaPeriodExhaustionService>(Exhaustion);
            services.AddSingleton<IReceiptProcessingAttemptStore>(Attempts);
            services.AddSingleton<IReceiptDuplicateFlagStore>(DuplicateFlags);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(Clock);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeReceiptRepository Receipts { get; } = new();

        public FakeMerchantRepository Merchants { get; } = new();

        public FakeCategoryRuleRepository CategoryRules { get; } = new();

        public FakeReceiptImageStore Images { get; } = new();

        public StubReceiptAnalyzer Analyzer { get; }

        public FakeQuotaReservationService Quota { get; }

        public FakeQuotaPeriodExhaustionService Exhaustion { get; } = new();

        public List<int> Sweeps => Receipts.QueueSweeps;

        public FakeReceiptProcessingAttemptStore Attempts { get; } = new();

        public FakeReceiptDuplicateFlagStore DuplicateFlags { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; }

        public FakeClock Clock { get; } = new(Now);

        public List<string> Journal { get; } = [];

        public Receipt Queued(
            Guid? owner = null,
            string contentType = "image/jpeg",
            bool withImage = true)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), owner ?? Owner, Now);

            receipt.Queue(Now);

            Receipts.Added.Add(receipt);

            if (withImage)
            {
                Images.Stored.Add((receipt.Id, receipt.UserId, [1, 2, 3], contentType));
            }

            return receipt;
        }

        public Receipt At(ReceiptStatus status)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), Owner, Now);

            switch (status)
            {
                case ReceiptStatus.Uploaded:
                    break;

                case ReceiptStatus.WaitingForQuota:
                    receipt.Queue(Now);
                    receipt.WaitForQuota(
                        ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                        Now,
                        NextRenewal);
                    break;

                case ReceiptStatus.Processing:
                    receipt.Queue(Now);
                    receipt.BeginProcessing(Now);
                    break;

                case ReceiptStatus.Failed:
                    receipt.Queue(Now);
                    receipt.BeginProcessing(Now);
                    receipt.Fail(ReceiptFailureReason.ProviderError, Now);
                    break;

                default:
                    receipt.Queue(Now);
                    receipt.BeginProcessing(Now);
                    receipt.CompleteExtraction(Now);

                    if (status is ReceiptStatus.Confirmed)
                    {
                        receipt.Confirm(Now);
                    }

                    break;
            }

            Receipts.Added.Add(receipt);

            return receipt;
        }

        public Task<Result<ReceiptProcessingResult>> ProcessAsync(
            ReceiptId id,
            CancellationToken cancellationToken = default) =>
            SendAsync(new ProcessReceipt(Owner, id), cancellationToken);

        public Task<Result<ReceiptProcessingResult>> SendAsync(
            ProcessReceipt command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
