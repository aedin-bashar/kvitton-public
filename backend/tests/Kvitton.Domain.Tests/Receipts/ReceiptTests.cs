using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 8, 2, 9, 15, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Later = UploadedAt.AddHours(1);

    private static readonly Trigger[] Triggers =
    [
        new(
            nameof(Receipt.Queue),
            ReceiptStatus.Queued,
            [ReceiptStatus.Uploaded],
            (receipt, now) => receipt.Queue(now)),
        new(
            nameof(Receipt.BeginProcessing),
            ReceiptStatus.Processing,
            [ReceiptStatus.Queued],
            (receipt, now) => receipt.BeginProcessing(now)),
        new(
            nameof(Receipt.WaitForQuota),
            ReceiptStatus.WaitingForQuota,
            [ReceiptStatus.Queued, ReceiptStatus.Processing],
            (receipt, now) =>
                receipt.WaitForQuota(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, now, null)),
        new(
            nameof(Receipt.CompleteExtraction),
            ReceiptStatus.NeedsReview,
            [ReceiptStatus.Processing],
            (receipt, now) => receipt.CompleteExtraction(now)),
        new(
            nameof(Receipt.Fail),
            ReceiptStatus.Failed,
            [ReceiptStatus.Processing],
            (receipt, now) => receipt.Fail(ReceiptFailureReason.ProviderError, now)),
        new(
            nameof(Receipt.RecoverToQueue),
            ReceiptStatus.Queued,
            [ReceiptStatus.Processing],
            (receipt, now) => receipt.RecoverToQueue(now)),
        new(
            nameof(Receipt.Requeue),
            ReceiptStatus.Queued,
            [ReceiptStatus.WaitingForQuota],
            (receipt, now) => receipt.Requeue(now)),
        new(
            nameof(Receipt.Confirm),
            ReceiptStatus.Confirmed,
            [ReceiptStatus.NeedsReview],
            (receipt, now) => receipt.Confirm(now)),
        new(
            nameof(Receipt.Reopen),
            ReceiptStatus.NeedsReview,
            [ReceiptStatus.Confirmed],
            (receipt, now) => receipt.Reopen(now)),
        new(
            nameof(Receipt.Retry),
            ReceiptStatus.Queued,
            [ReceiptStatus.Failed],
            (receipt, now) => receipt.Retry(now)),
    ];

    public static TheoryData<string, ReceiptStatus> LegalMoves()
    {
        var moves = new TheoryData<string, ReceiptStatus>();

        foreach (var trigger in Triggers)
        {
            foreach (var from in trigger.From)
            {
                moves.Add(trigger.Name, from);
            }
        }

        return moves;
    }

    public static TheoryData<string, ReceiptStatus> RefusedMoves()
    {
        var moves = new TheoryData<string, ReceiptStatus>();

        foreach (var trigger in Triggers)
        {
            foreach (var from in Enum.GetValues<ReceiptStatus>().Where(status => !trigger.From.Contains(status)))
            {
                moves.Add(trigger.Name, from);
            }
        }

        return moves;
    }

    [Theory]
    [MemberData(nameof(LegalMoves))]
    public void A_legal_move_lands_where_the_specification_says(string triggerName, ReceiptStatus from)
    {
        var trigger = TriggerNamed(triggerName);
        var receipt = InStatus(from);
        var created = receipt.CreatedAtUtc;

        trigger.Invoke(receipt, Later);

        Assert.Equal(trigger.To, receipt.Status);
        Assert.Equal(Later, receipt.UpdatedAtUtc);
        Assert.Equal(created, receipt.CreatedAtUtc);
    }

    [Theory]
    [MemberData(nameof(RefusedMoves))]
    public void A_refused_move_throws_and_changes_nothing(string triggerName, ReceiptStatus from)
    {
        var trigger = TriggerNamed(triggerName);
        var receipt = InStatus(from);
        var before = Snapshot.Of(receipt);

        var failure = Assert.Throws<InvalidReceiptTransitionException>(
            () => trigger.Invoke(receipt, Later));

        Assert.Equal(receipt.Id, failure.ReceiptId);
        Assert.Equal(from, failure.From);
        Assert.Equal(trigger.To, failure.To);
        Assert.Equal(triggerName, failure.Trigger);

        Assert.Equal(before, Snapshot.Of(receipt));
    }

    [Fact]
    public void The_triggers_cover_the_transition_table_exactly()
    {
        var moves = Triggers
            .SelectMany(trigger => trigger.From.Select(from => new ReceiptTransition(from, trigger.To)))
            .Append(new ReceiptTransition(ReceiptStatus.NeedsReview, ReceiptStatus.Queued))
            .Append(new ReceiptTransition(ReceiptStatus.Confirmed, ReceiptStatus.Queued))
            .Append(new ReceiptTransition(ReceiptStatus.Processing, ReceiptStatus.Confirmed))
            .ToArray();

        Assert.Equal(
            ReceiptTransitions.All.OrderBy(move => move.From).ThenBy(move => move.To),
            moves.OrderBy(move => move.From).ThenBy(move => move.To));
    }

    [Fact]
    public void Requeuing_a_failed_receipt_is_refused_even_though_the_pair_is_legal()
    {
        var receipt = InStatus(ReceiptStatus.Failed);

        Assert.True(ReceiptTransitions.IsAllowed(ReceiptStatus.Failed, ReceiptStatus.Queued));

        var failure = Assert.Throws<InvalidReceiptTransitionException>(() => receipt.Requeue(Later));

        Assert.Equal(nameof(Receipt.Requeue), failure.Trigger);
        Assert.Equal(ReceiptStatus.Failed, receipt.Status);

        receipt.Retry(Later);

        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
    }

    [Fact]
    public void A_new_receipt_is_uploaded_and_nothing_else()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

        Assert.Equal(ReceiptStatus.Uploaded, receipt.Status);
        Assert.Null(receipt.WaitingReason);
        Assert.Null(receipt.FailureReason);
        Assert.Null(receipt.WaitingSinceUtc);
        Assert.Null(receipt.NextAutomaticRetryAtUtc);
        Assert.Null(receipt.LastProcessingAttemptAtUtc);
        Assert.Null(receipt.ConfirmedAtUtc);
        Assert.Equal(0, receipt.ProcessingAttemptCount);
        Assert.Equal(UploadedAt, receipt.CreatedAtUtc);
        Assert.Equal(UploadedAt, receipt.UpdatedAtUtc);
    }

    [Fact]
    public void The_ordinary_life_of_a_receipt_runs_end_to_end()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

        receipt.Queue(UploadedAt.AddSeconds(1));
        receipt.BeginProcessing(UploadedAt.AddSeconds(11));
        receipt.CompleteExtraction(UploadedAt.AddSeconds(14));
        receipt.Confirm(UploadedAt.AddMinutes(3));

        Assert.Equal(ReceiptStatus.Confirmed, receipt.Status);
        Assert.Equal(UploadedAt.AddMinutes(3), receipt.ConfirmedAtUtc);
        Assert.Equal(1, receipt.ProcessingAttemptCount);
        Assert.Null(receipt.WaitingReason);
        Assert.Null(receipt.FailureReason);
    }

    [Theory]
    [InlineData(ReceiptWaitingReason.MonthlyFreeQuotaExhausted)]
    [InlineData(ReceiptWaitingReason.UserMonthlyCapReached)]
    [InlineData(ReceiptWaitingReason.ProviderUnavailable)]
    public void A_waiting_receipt_records_which_limit_it_hit(ReceiptWaitingReason reason)
    {
        var retryAt = new DateTimeOffset(2026, 9, 1, 0, 15, 0, TimeSpan.Zero);
        var receipt = InStatus(ReceiptStatus.Queued);

        receipt.WaitForQuota(reason, Later, retryAt);

        Assert.Equal(ReceiptStatus.WaitingForQuota, receipt.Status);
        Assert.Equal(reason, receipt.WaitingReason);
        Assert.Equal(retryAt, receipt.NextAutomaticRetryAtUtc);
        Assert.Equal(Later, receipt.WaitingSinceUtc);

        Assert.Null(receipt.FailureReason);
    }

    [Fact]
    public void A_retry_date_nobody_can_know_is_left_unknown()
    {
        var receipt = InStatus(ReceiptStatus.Queued);

        receipt.WaitForQuota(ReceiptWaitingReason.ProviderUnavailable, Later, null);

        Assert.Null(receipt.NextAutomaticRetryAtUtc);
    }

    [Fact]
    public void Leaving_the_waiting_state_clears_the_reason_and_the_retry_date()
    {
        var receipt = InStatus(ReceiptStatus.Queued);
        receipt.WaitForQuota(
            ReceiptWaitingReason.UserMonthlyCapReached,
            Later,
            Later.AddDays(30));

        receipt.Requeue(Later.AddDays(30));

        Assert.Null(receipt.WaitingReason);
        Assert.Null(receipt.NextAutomaticRetryAtUtc);
    }

    [Fact]
    public void A_failed_receipt_records_what_went_wrong_and_forgets_it_on_retry()
    {
        var receipt = InStatus(ReceiptStatus.Processing);

        receipt.Fail(ReceiptFailureReason.ProviderTimeout, Later);

        Assert.Equal(ReceiptFailureReason.ProviderTimeout, receipt.FailureReason);
        Assert.Null(receipt.WaitingReason);

        receipt.Retry(Later.AddMinutes(5));

        Assert.Null(receipt.FailureReason);
    }

    [Fact]
    public void Waiting_since_is_stamped_once_and_survives_a_second_disappointment()
    {
        var firstWait = Later;
        var receipt = InStatus(ReceiptStatus.Queued);
        receipt.WaitForQuota(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, firstWait, null);

        receipt.Requeue(firstWait.AddDays(30));
        receipt.WaitForQuota(
            ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
            firstWait.AddDays(30).AddSeconds(1),
            null);

        Assert.Equal(firstWait, receipt.WaitingSinceUtc);
    }

    [Theory]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public void Leaving_the_queue_for_good_ends_the_wait(ReceiptStatus destination)
    {
        var receipt = InStatus(ReceiptStatus.Queued);
        receipt.WaitForQuota(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, Later, null);
        receipt.Requeue(Later.AddDays(30));

        Assert.NotNull(receipt.WaitingSinceUtc);

        receipt.BeginProcessing(Later.AddDays(30).AddSeconds(1));

        if (destination is ReceiptStatus.Failed)
        {
            receipt.Fail(ReceiptFailureReason.UnreadableImage, Later.AddDays(30).AddSeconds(4));
        }
        else
        {
            receipt.CompleteExtraction(Later.AddDays(30).AddSeconds(4));

            if (destination is ReceiptStatus.Confirmed)
            {
                receipt.Confirm(Later.AddDays(31));
            }
        }

        Assert.Equal(destination, receipt.Status);
        Assert.Null(receipt.WaitingSinceUtc);
    }

    [Fact]
    public void Claims_are_counted_and_never_reset()
    {
        var receipt = InStatus(ReceiptStatus.Queued);

        receipt.BeginProcessing(Later);
        Assert.Equal(1, receipt.ProcessingAttemptCount);
        Assert.Equal(Later, receipt.LastProcessingAttemptAtUtc);

        receipt.RecoverToQueue(Later.AddMinutes(10));
        Assert.Equal(1, receipt.ProcessingAttemptCount);

        receipt.BeginProcessing(Later.AddMinutes(11));
        Assert.Equal(2, receipt.ProcessingAttemptCount);
        Assert.Equal(Later.AddMinutes(11), receipt.LastProcessingAttemptAtUtc);

        receipt.CompleteExtraction(Later.AddMinutes(12));
        Assert.Equal(2, receipt.ProcessingAttemptCount);
    }

    [Fact]
    public void Confirming_is_recorded_and_reopening_takes_it_back()
    {
        var receipt = InStatus(ReceiptStatus.NeedsReview);

        receipt.Confirm(Later);
        Assert.Equal(Later, receipt.ConfirmedAtUtc);

        receipt.Reopen(Later.AddDays(1));
        Assert.Null(receipt.ConfirmedAtUtc);
        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);

        receipt.Confirm(Later.AddDays(2));
        Assert.Equal(Later.AddDays(2), receipt.ConfirmedAtUtc);
    }

    [Fact]
    public void An_instant_handed_over_in_another_offset_is_stored_in_utc()
    {
        var stockholm = new DateTimeOffset(2026, 8, 2, 11, 15, 0, TimeSpan.FromHours(2));
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), stockholm);

        Assert.Equal(TimeSpan.Zero, receipt.CreatedAtUtc.Offset);
        Assert.Equal(stockholm.UtcDateTime, receipt.CreatedAtUtc.UtcDateTime);

        receipt.Queue(stockholm.AddMinutes(1));
        receipt.WaitForQuota(
            ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
            stockholm.AddMinutes(2),
            stockholm.AddDays(30));

        Assert.Equal(TimeSpan.Zero, receipt.UpdatedAtUtc.Offset);
        Assert.Equal(TimeSpan.Zero, receipt.WaitingSinceUtc!.Value.Offset);
        Assert.Equal(TimeSpan.Zero, receipt.NextAutomaticRetryAtUtc!.Value.Offset);
        Assert.Equal(stockholm.AddDays(30).UtcDateTime, receipt.NextAutomaticRetryAtUtc.Value.UtcDateTime);
    }

    [Fact]
    public void Two_receipts_are_the_same_receipt_when_they_carry_the_same_id()
    {
        var id = ReceiptId.New();
        var user = Guid.NewGuid();
        var one = Receipt.Upload(id, user, UploadedAt);
        var other = Receipt.Upload(id, user, UploadedAt);

        other.Queue(Later);

        Assert.Equal(one, other);
        Assert.Equal(one.GetHashCode(), other.GetHashCode());
        Assert.NotEqual(one, Receipt.Upload(ReceiptId.New(), user, UploadedAt));
    }

    private static Receipt InStatus(ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

        if (status is ReceiptStatus.Uploaded)
        {
            return receipt;
        }

        receipt.Queue(UploadedAt.AddSeconds(1));

        switch (status)
        {
            case ReceiptStatus.Queued:
                return receipt;

            case ReceiptStatus.WaitingForQuota:
                receipt.WaitForQuota(
                    ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                    UploadedAt.AddSeconds(11),
                    null);
                return receipt;

            default:
                receipt.BeginProcessing(UploadedAt.AddSeconds(11));
                break;
        }

        switch (status)
        {
            case ReceiptStatus.Processing:
                return receipt;

            case ReceiptStatus.Failed:
                receipt.Fail(ReceiptFailureReason.ProviderError, UploadedAt.AddSeconds(14));
                return receipt;

            default:
                receipt.CompleteExtraction(UploadedAt.AddSeconds(14));
                break;
        }

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(UploadedAt.AddMinutes(3));
        }

        return receipt;
    }

    private static Trigger TriggerNamed(string name) =>
        Triggers.Single(trigger => trigger.Name == name);

    private sealed record Trigger(
        string Name,
        ReceiptStatus To,
        ReceiptStatus[] From,
        Action<Receipt, DateTimeOffset> Invoke);

    private sealed record Snapshot(
        ReceiptStatus Status,
        ReceiptWaitingReason? WaitingReason,
        ReceiptFailureReason? FailureReason,
        DateTimeOffset? WaitingSinceUtc,
        DateTimeOffset? NextAutomaticRetryAtUtc,
        DateTimeOffset? LastProcessingAttemptAtUtc,
        int ProcessingAttemptCount,
        DateTimeOffset? ConfirmedAtUtc,
        DateOnly? ReturnDeadlineDate,
        DateTimeOffset UpdatedAtUtc)
    {
        public static Snapshot Of(Receipt receipt) =>
            new(
                receipt.Status,
                receipt.WaitingReason,
                receipt.FailureReason,
                receipt.WaitingSinceUtc,
                receipt.NextAutomaticRetryAtUtc,
                receipt.LastProcessingAttemptAtUtc,
                receipt.ProcessingAttemptCount,
                receipt.ConfirmedAtUtc,
                receipt.ReturnDeadlineDate,
                receipt.UpdatedAtUtc);
    }
}
