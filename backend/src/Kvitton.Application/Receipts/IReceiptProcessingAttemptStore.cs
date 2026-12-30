using System.Text.RegularExpressions;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public enum ProcessingAttemptOutcome : byte
{
    Succeeded = 1,

    QuotaExhausted = 2,

    Throttled = 3,

    Unreadable = 4,

    ProviderError = 5,

    InternalError = 6,
}

public sealed partial record NewProcessingAttempt
{
    public const int MaxProviderOperationIdLength = 200;

    public const int MaxErrorCodeLength = 100;

    public const int MaxErrorDetailLength = 1000;

    public const string RedactionMarker = "[redacted]";

    private const int MaxScannedLength = 4096;

    private NewProcessingAttempt(
        ReceiptId receiptId,
        int attemptNumber,
        ProcessingAttemptOutcome outcome,
        DateTimeOffset startedAtUtc,
        DateTimeOffset finishedAtUtc,
        int durationMs,
        Guid? quotaReservationId,
        string? providerOperationId,
        string? errorCode,
        string? errorDetail)
    {
        ReceiptId = receiptId;
        AttemptNumber = attemptNumber;
        Outcome = outcome;
        StartedAtUtc = startedAtUtc;
        FinishedAtUtc = finishedAtUtc;
        DurationMs = durationMs;
        QuotaReservationId = quotaReservationId;
        ProviderOperationId = providerOperationId;
        ErrorCode = errorCode;
        ErrorDetail = errorDetail;
    }

    public ReceiptId ReceiptId { get; }

    public int AttemptNumber { get; }

    public ProcessingAttemptOutcome Outcome { get; }

    public DateTimeOffset StartedAtUtc { get; }

    public DateTimeOffset FinishedAtUtc { get; }

    public int DurationMs { get; }

    public Guid? QuotaReservationId { get; }

    public string? ProviderOperationId { get; }

    public string? ErrorCode { get; }

    public string? ErrorDetail { get; }

    public static NewProcessingAttempt Ended(
        ReceiptId receiptId,
        int attemptNumber,
        ProcessingAttemptOutcome outcome,
        DateTimeOffset startedAtUtc,
        DateTimeOffset finishedAtUtc,
        Guid? quotaReservationId = null,
        string? providerOperationId = null,
        string? errorCode = null,
        string? errorDetail = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attemptNumber, 1);

        var started = startedAtUtc.ToUniversalTime();
        var finished = finishedAtUtc.ToUniversalTime();

        return new NewProcessingAttempt(
            receiptId,
            attemptNumber,
            outcome,
            started,
            finished,
            Duration(started, finished),
            quotaReservationId,
            Truncate(providerOperationId, MaxProviderOperationIdLength),
            Truncate(errorCode, MaxErrorCodeLength),
            Truncate(Redact(errorDetail), MaxErrorDetailLength));
    }

    [GeneratedRegex(
        @"(?<![0-9])(?:[0-9][ -]?){11,18}[0-9](?![0-9])",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex CardLikeDigits();

    private static int Duration(DateTimeOffset startedAtUtc, DateTimeOffset finishedAtUtc)
    {
        var elapsed = finishedAtUtc - startedAtUtc;

        return elapsed <= TimeSpan.Zero
            ? 0
            : (int)Math.Min(elapsed.TotalMilliseconds, int.MaxValue);
    }

    private static string? Redact(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
        {
            return null;
        }

        var scanned = detail.Length <= MaxScannedLength ? detail : detail[..MaxScannedLength];

        return CardLikeDigits().Replace(scanned, RedactionMarker);
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();

        return trimmed.Length <= maxLength
            ? trimmed
            : string.Concat(trimmed.AsSpan(0, maxLength - 1), "…");
    }
}

public interface IReceiptProcessingAttemptStore
{
    public void Add(NewProcessingAttempt attempt);
}
