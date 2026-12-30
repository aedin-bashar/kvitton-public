using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class RecoverStuckReceiptsTests
{
    private static readonly Guid Owner = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000dd01");

    private static readonly Guid Stranger = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000dd02");

    private static readonly DateTimeOffset Now = new(2026, 8, 7, 11, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(15);

    [Fact]
    public async Task A_page_still_held_is_marked_uncertain_and_the_receipt_fails()
    {
        var world = new World();

        var receipt = world.Stuck(QuotaReservationStatus.Reserved);

        var result = await world.RecoverAsync();

        Assert.Equal(new RecoveredStuckReceipts(Requeued: 0, Failed: 1), result.Value);
        Assert.Equal(ReceiptStatus.Failed, receipt.Status);
        Assert.Equal(ReceiptFailureReason.InternalError, receipt.FailureReason);

        var (reservationId, settlement, nowUtc) = Assert.Single(world.Quota.Settlements);

        Assert.Equal(world.ReservationOf(receipt), reservationId);
        Assert.Equal(QuotaSettlement.Uncertain, settlement);
        Assert.Equal(Now, nowUtc);
    }

    [Fact]
    public async Task A_released_page_sends_the_receipt_back_to_the_queue()
    {
        var world = new World();

        var receipt = world.Stuck(QuotaReservationStatus.Released);

        var result = await world.RecoverAsync();

        Assert.Equal(new RecoveredStuckReceipts(Requeued: 1, Failed: 0), result.Value);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);

        Assert.Empty(world.Quota.Settlements);
    }

    [Fact]
    public async Task A_completed_page_fails_the_receipt_rather_than_paying_again()
    {
        var world = new World();

        var receipt = world.Stuck(QuotaReservationStatus.Completed);

        var result = await world.RecoverAsync();

        Assert.Equal(new RecoveredStuckReceipts(Requeued: 0, Failed: 1), result.Value);
        Assert.Equal(ReceiptStatus.Failed, receipt.Status);
        Assert.Empty(world.Quota.Settlements);
    }

    [Fact]
    public async Task A_page_already_uncertain_fails_the_receipt_and_is_not_settled_again()
    {
        var world = new World();

        var receipt = world.Stuck(QuotaReservationStatus.Uncertain);

        var result = await world.RecoverAsync();

        Assert.Equal(new RecoveredStuckReceipts(Requeued: 0, Failed: 1), result.Value);
        Assert.Equal(ReceiptStatus.Failed, receipt.Status);
        Assert.Empty(world.Quota.Settlements);
    }

    [Fact]
    public async Task A_receipt_with_no_reservation_at_all_fails()
    {
        var world = new World();

        var receipt = world.Stuck(reservation: null);

        var result = await world.RecoverAsync();

        Assert.Equal(new RecoveredStuckReceipts(Requeued: 0, Failed: 1), result.Value);
        Assert.Equal(ReceiptStatus.Failed, receipt.Status);
        Assert.Empty(world.Quota.Settlements);
    }

    [Theory]
    [InlineData(QuotaReservationStatus.Reserved)]
    [InlineData(QuotaReservationStatus.Completed)]
    [InlineData(QuotaReservationStatus.Uncertain)]
    public async Task Every_failure_reads_as_an_internal_error(QuotaReservationStatus status)
    {
        var world = new World();

        var receipt = world.Stuck(status);

        await world.RecoverAsync();

        Assert.Equal(ReceiptFailureReason.InternalError, receipt.FailureReason);
    }

    [Fact]
    public async Task An_ambiguous_receipt_can_still_be_retried_by_its_owner()
    {
        var world = new World();

        var receipt = world.Stuck(QuotaReservationStatus.Reserved);

        await world.RecoverAsync();

        receipt.Retry(Now);

        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
    }

    [Fact]
    public async Task A_receipt_claimed_within_the_timeout_is_not_touched()
    {
        var world = new World();

        var receipt = world.Stuck(QuotaReservationStatus.Reserved, claimedAt: Now.AddMinutes(-14));

        var result = await world.RecoverAsync();

        Assert.Equal(0, result.Value.Count);
        Assert.Equal(ReceiptStatus.Processing, receipt.Status);
        Assert.Empty(world.Quota.Settlements);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_pass_asks_for_claims_older_than_now_less_the_timeout()
    {
        var world = new World();

        await world.RecoverAsync();

        var (claimedBefore, limit) = Assert.Single(world.Receipts.StuckReads);

        Assert.Equal(Now - Timeout, claimedBefore);
        Assert.Equal(20, limit);
    }

    [Fact]
    public async Task A_longer_timeout_reaches_the_query()
    {
        var world = new World();

        await world.RecoverAsync(timeout: TimeSpan.FromHours(2));

        var (claimedBefore, _) = Assert.Single(world.Receipts.StuckReads);

        Assert.Equal(Now.AddHours(-2), claimedBefore);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public async Task Receipts_in_any_other_state_are_not_touched(ReceiptStatus status)
    {
        var world = new World();

        var receipt = world.At(status);

        var result = await world.RecoverAsync();

        Assert.Equal(0, result.Value.Count);
        Assert.Equal(status, receipt.Status);
    }

    [Fact]
    public async Task The_longest_abandoned_claim_is_dealt_with_first_across_accounts()
    {
        var world = new World();

        var recent = world.Stuck(QuotaReservationStatus.Released, claimedAt: Now.AddMinutes(-20));

        var ancient = world.Stuck(
            QuotaReservationStatus.Released,
            claimedAt: Now.AddDays(-3),
            owner: Stranger);

        await world.RecoverAsync(limit: 1);

        Assert.Equal(ReceiptStatus.Queued, ancient.Status);
        Assert.Equal(ReceiptStatus.Processing, recent.Status);
    }

    [Fact]
    public async Task Nothing_is_staged_while_the_ledger_is_being_settled()
    {
        var world = new World();

        world.Stuck(QuotaReservationStatus.Reserved);
        world.Stuck(QuotaReservationStatus.Reserved, owner: Stranger);

        var moved = new List<int>();

        world.Quota.OnSettle = () => moved.Add(world.MovedSoFar());

        var result = await world.RecoverAsync();

        Assert.Equal(2, result.Value.Failed);
        Assert.Equal(2, world.Quota.Settlements.Count);

        Assert.Equal([0, 0], moved);
    }

    [Fact]
    public async Task Three_stuck_receipts_are_one_commit()
    {
        var world = new World();

        world.Stuck(QuotaReservationStatus.Reserved);
        world.Stuck(QuotaReservationStatus.Released);
        world.Stuck(QuotaReservationStatus.Completed);

        var result = await world.RecoverAsync();

        Assert.Equal(new RecoveredStuckReceipts(Requeued: 1, Failed: 2), result.Value);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_empty_pass_writes_nothing()
    {
        var world = new World();

        var result = await world.RecoverAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.Count);
        Assert.Empty(world.Quota.LookedUp);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_pass_that_settled_but_did_not_save_reaches_the_same_verdict_next_time()
    {
        var world = new World();

        var abandoned = world.Stuck(QuotaReservationStatus.Reserved);

        world.UnitOfWork.Throws = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => world.RecoverAsync());

        Assert.Equal(QuotaReservationStatus.Uncertain, world.Quota.Ledger[abandoned.Id].Status);

        var receipt = world.Reload(abandoned);

        world.UnitOfWork.Throws = false;

        var result = await world.RecoverAsync();

        Assert.Equal(new RecoveredStuckReceipts(Requeued: 0, Failed: 1), result.Value);
        Assert.Equal(ReceiptStatus.Failed, receipt.Status);

        Assert.Single(world.Quota.Settlements);
    }

    [Fact]
    public async Task The_whole_pass_is_stamped_with_one_instant()
    {
        var world = new World();

        var first = world.Stuck(QuotaReservationStatus.Reserved);
        var second = world.Stuck(QuotaReservationStatus.Released);

        await world.RecoverAsync();

        Assert.Equal(Now, first.UpdatedAtUtc);
        Assert.Equal(Now, second.UpdatedAtUtc);
    }

    [Fact]
    public async Task The_cancellation_token_reaches_the_read_the_ledger_and_the_save()
    {
        var world = new World();

        world.Stuck(QuotaReservationStatus.Reserved);

        using var cancellation = new CancellationTokenSource();

        await world.RecoverAsync(cancellationToken: cancellation.Token);

        Assert.Equal(cancellation.Token, world.Receipts.LastStuckToken);
        Assert.Equal(cancellation.Token, world.Quota.LastLookupToken);
        Assert.Equal(cancellation.Token, world.Quota.LastSettleToken);
        Assert.Equal(cancellation.Token, world.UnitOfWork.LastToken);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_timeout_that_is_not_positive_is_refused(int minutes) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RecoverStuckReceipts(TimeSpan.FromMinutes(minutes)));

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            UnitOfWork = new FakeUnitOfWork(Receipts);

            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IReceiptRepository>(Receipts);
            services.AddSingleton<IQuotaReservationService>(Quota);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(Clock);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeReceiptRepository Receipts { get; } = new();

        public FakeQuotaReservationService Quota { get; } = FakeQuotaReservationService.Granting();

        public FakeUnitOfWork UnitOfWork { get; }

        public FakeClock Clock { get; } = new(Now);

        public Receipt Stuck(
            QuotaReservationStatus? reservation,
            DateTimeOffset? claimedAt = null,
            Guid? owner = null)
        {
            var claimed = claimedAt ?? Now.AddHours(-1);

            var receipt = Receipt.Upload(ReceiptId.New(), owner ?? Owner, claimed);

            receipt.Queue(claimed);
            receipt.BeginProcessing(claimed);

            Receipts.Added.Add(receipt);

            if (reservation is { } status)
            {
                Quota.Hold(receipt.Id, status);
            }

            return receipt;
        }

        public Guid ReservationOf(Receipt receipt) => Quota.Ledger[receipt.Id].Id;

        public Receipt Reload(Receipt receipt)
        {
            Receipts.Added.Remove(receipt);

            var claimed = receipt.LastProcessingAttemptAtUtc ?? receipt.CreatedAtUtc;

            var reread = Receipt.Upload(receipt.Id, receipt.UserId, receipt.CreatedAtUtc);

            reread.Queue(receipt.CreatedAtUtc);
            reread.BeginProcessing(claimed);

            Receipts.Added.Add(reread);

            return reread;
        }

        public int MovedSoFar() =>
            Receipts.Added.Count(receipt => receipt.Status is not ReceiptStatus.Processing);

        public Receipt At(ReceiptStatus status)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), Owner, Now);

            switch (status)
            {
                case ReceiptStatus.Uploaded:
                    break;

                case ReceiptStatus.Queued:
                    receipt.Queue(Now);
                    break;

                case ReceiptStatus.WaitingForQuota:
                    receipt.Queue(Now);
                    receipt.WaitForQuota(ReceiptWaitingReason.UserMonthlyCapReached, Now, null);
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

        public async Task<Result<RecoveredStuckReceipts>> RecoverAsync(
            TimeSpan? timeout = null,
            int? limit = null,
            CancellationToken cancellationToken = default)
        {
            Receipts.StuckLimit = limit;

            return await _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new RecoverStuckReceipts(timeout ?? Timeout), cancellationToken);
        }
    }
}
