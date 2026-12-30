using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Tests.Receipts;

public class ProcessingAttemptTests
{
    private static readonly DateTimeOffset Started =
        new(2026, 8, 10, 9, 30, 0, TimeSpan.Zero);

    private static NewProcessingAttempt Attempt(
        string? errorDetail = null,
        string? errorCode = null,
        string? providerOperationId = null,
        DateTimeOffset? finishedAtUtc = null,
        DateTimeOffset? startedAtUtc = null,
        int attemptNumber = 1) =>
        NewProcessingAttempt.Ended(
            ReceiptId.New(),
            attemptNumber,
            ProcessingAttemptOutcome.ProviderError,
            startedAtUtc ?? Started,
            finishedAtUtc ?? Started.AddMilliseconds(1250),
            quotaReservationId: Guid.NewGuid(),
            providerOperationId,
            errorCode,
            errorDetail);

    [Theory]
    [InlineData("4111111111111111")]
    [InlineData("4111 1111 1111 1111")]
    [InlineData("4111-1111-1111-1111")]
    [InlineData("4111-1111 1111-1111")]
    [InlineData("378282246310005")]
    [InlineData("123456789012")]
    [InlineData("1234567890123456789")]
    public void A_card_like_sequence_never_reaches_the_column(string card)
    {
        var attempt = Attempt(errorDetail: $"Rejected the payment line {card} at the provider.");

        Assert.DoesNotContain(card, attempt.ErrorDetail!, StringComparison.Ordinal);
        Assert.Contains(NewProcessingAttempt.RedactionMarker, attempt.ErrorDetail!, StringComparison.Ordinal);

        Assert.StartsWith("Rejected the payment line ", attempt.ErrorDetail!, StringComparison.Ordinal);
        Assert.EndsWith(" at the provider.", attempt.ErrorDetail, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_card_like_sequence_in_one_message_goes()
    {
        var attempt = Attempt(
            errorDetail: "Two lines: 4111111111111111 and 5500 0000 0000 0004 both refused.");

        Assert.DoesNotContain("4111", attempt.ErrorDetail!, StringComparison.Ordinal);
        Assert.DoesNotContain("5500", attempt.ErrorDetail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("HTTP 429 after 30012 ms, operation 8821")]
    [InlineData("Eleven digits: 12345678901")]
    [InlineData("2026-08-10T09:30:00Z")]
    public void Ordinary_numbers_are_left_alone(string detail)
    {
        Assert.Equal(detail, Attempt(errorDetail: detail).ErrorDetail);
    }

    [Fact]
    public void A_run_longer_than_a_card_is_not_a_card()
    {
        const string Detail = "Correlation 1234567890123456789012345 failed.";

        Assert.Equal(Detail, Attempt(errorDetail: Detail).ErrorDetail);
    }

    [Fact]
    public void A_card_beyond_the_column_is_redacted_before_anything_is_cut()
    {
        var detail = new string('x', 990) + " 4111111111111111 " + new string('y', 500);

        var attempt = Attempt(errorDetail: detail);

        Assert.DoesNotContain("4111", attempt.ErrorDetail!, StringComparison.Ordinal);
        Assert.DoesNotContain("11111111", attempt.ErrorDetail, StringComparison.Ordinal);
        Assert.Equal(NewProcessingAttempt.MaxErrorDetailLength, attempt.ErrorDetail!.Length);
    }

    [Fact]
    public void A_detail_longer_than_the_column_is_cut_and_says_so()
    {
        var attempt = Attempt(errorDetail: new string('d', 4000));

        Assert.Equal(NewProcessingAttempt.MaxErrorDetailLength, attempt.ErrorDetail!.Length);
        Assert.EndsWith("…", attempt.ErrorDetail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_code_and_an_operation_id_are_cut_to_their_own_columns()
    {
        var attempt = Attempt(
            errorCode: new string('c', 400),
            providerOperationId: new string('o', 400));

        Assert.Equal(NewProcessingAttempt.MaxErrorCodeLength, attempt.ErrorCode!.Length);
        Assert.Equal(
            NewProcessingAttempt.MaxProviderOperationIdLength,
            attempt.ProviderOperationId!.Length);
    }

    [Fact]
    public void What_fits_is_stored_as_it_was_given()
    {
        var attempt = Attempt(
            errorDetail: "The provider returned 500.",
            errorCode: "InternalServerError",
            providerOperationId: "3f2a-c19b");

        Assert.Equal("The provider returned 500.", attempt.ErrorDetail);
        Assert.Equal("InternalServerError", attempt.ErrorCode);
        Assert.Equal("3f2a-c19b", attempt.ProviderOperationId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_absent_diagnostic_is_null(string? value)
    {
        var attempt = Attempt(errorDetail: value, errorCode: value, providerOperationId: value);

        Assert.Null(attempt.ErrorDetail);
        Assert.Null(attempt.ErrorCode);
        Assert.Null(attempt.ProviderOperationId);
    }

    [Fact]
    public void Surrounding_whitespace_is_trimmed()
    {
        Assert.Equal("timed out", Attempt(errorDetail: "  timed out\r\n").ErrorDetail);
    }

    [Fact]
    public void The_duration_is_derived_from_the_two_instants()
    {
        var attempt = Attempt(finishedAtUtc: Started.AddSeconds(42));

        Assert.Equal(42_000, attempt.DurationMs);
        Assert.Equal(Started, attempt.StartedAtUtc);
        Assert.Equal(Started.AddSeconds(42), attempt.FinishedAtUtc);
    }

    [Fact]
    public void A_run_that_appears_to_end_before_it_started_lasts_no_time_at_all()
    {
        Assert.Equal(0, Attempt(finishedAtUtc: Started.AddSeconds(-5)).DurationMs);
    }

    [Fact]
    public void The_instants_are_written_down_in_utc_whatever_offset_they_arrived_in()
    {
        var stockholm = new DateTimeOffset(2026, 8, 10, 11, 30, 0, TimeSpan.FromHours(2));

        var attempt = Attempt(startedAtUtc: stockholm, finishedAtUtc: stockholm.AddSeconds(1));

        Assert.Equal(TimeSpan.Zero, attempt.StartedAtUtc.Offset);
        Assert.Equal(TimeSpan.Zero, attempt.FinishedAtUtc.Offset);
        Assert.Equal(Started, attempt.StartedAtUtc);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_row_about_an_attempt_that_never_happened_is_refused(int attemptNumber)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Attempt(attemptNumber: attemptNumber));
    }

    [Fact]
    public void Everything_the_caller_decided_is_carried_through()
    {
        var receiptId = ReceiptId.New();
        var reservationId = Guid.NewGuid();

        var attempt = NewProcessingAttempt.Ended(
            receiptId,
            attemptNumber: 3,
            ProcessingAttemptOutcome.Succeeded,
            Started,
            Started.AddMilliseconds(900),
            reservationId);

        Assert.Equal(receiptId, attempt.ReceiptId);
        Assert.Equal(3, attempt.AttemptNumber);
        Assert.Equal(ProcessingAttemptOutcome.Succeeded, attempt.Outcome);
        Assert.Equal(reservationId, attempt.QuotaReservationId);
        Assert.Equal(900, attempt.DurationMs);
        Assert.Null(attempt.ErrorCode);
    }

    [Fact]
    public void The_stored_outcome_numbers_are_part_of_the_schema()
    {
        Assert.Equal(1, (byte)ProcessingAttemptOutcome.Succeeded);
        Assert.Equal(2, (byte)ProcessingAttemptOutcome.QuotaExhausted);
        Assert.Equal(3, (byte)ProcessingAttemptOutcome.Throttled);
        Assert.Equal(4, (byte)ProcessingAttemptOutcome.Unreadable);
        Assert.Equal(5, (byte)ProcessingAttemptOutcome.ProviderError);
        Assert.Equal(6, (byte)ProcessingAttemptOutcome.InternalError);

        Assert.DoesNotContain(
            (byte)0,
            Enum.GetValues<ProcessingAttemptOutcome>().Select(outcome => (byte)outcome));
    }
}
