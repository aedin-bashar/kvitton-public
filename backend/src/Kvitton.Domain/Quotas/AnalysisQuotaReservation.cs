using Kvitton.Domain.Common;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Quotas;

public sealed class AnalysisQuotaReservation : AggregateRoot<Guid>
{
    private AnalysisQuotaReservation()
    {
        PeriodKey = string.Empty;
    }

    private AnalysisQuotaReservation(
        Guid id,
        ReceiptId receiptId,
        Guid userId,
        string periodKey,
        int pageCount,
        DateTimeOffset reservedAtUtc)
        : base(id)
    {
        if (receiptId == default)
        {
            throw new ArgumentException("A reservation must name a receipt.", nameof(receiptId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A reservation must belong to a user.", nameof(userId));
        }

        if (pageCount < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageCount),
                pageCount,
                "A reservation is for at least one page.");
        }

        ReceiptId = receiptId;
        UserId = userId;
        PeriodKey = QuotaPeriodKey.Require(periodKey, nameof(periodKey));
        PageCount = pageCount;
        Status = QuotaReservationStatus.Reserved;
        ReservedAtUtc = Normalise(reservedAtUtc);
    }

    public ReceiptId ReceiptId { get; private set; }

    public Guid UserId { get; private set; }

    public string PeriodKey { get; private set; }

    public int PageCount { get; private set; }

    public QuotaReservationStatus Status { get; private set; }

    public DateTimeOffset ReservedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public bool IsOutstanding => Status is QuotaReservationStatus.Reserved;

    public static AnalysisQuotaReservation Reserve(
        Guid id,
        ReceiptId receiptId,
        Guid userId,
        string periodKey,
        int pageCount,
        DateTimeOffset reservedAtUtc) =>
        new(id, receiptId, userId, periodKey, pageCount, reservedAtUtc);

    public void Complete(DateTimeOffset nowUtc) =>
        Settle(QuotaReservationStatus.Completed, nowUtc, spent: true);

    public void Release(DateTimeOffset nowUtc) =>
        Settle(QuotaReservationStatus.Released, nowUtc, spent: false);

    public void MarkUncertain(DateTimeOffset nowUtc) =>
        Settle(QuotaReservationStatus.Uncertain, nowUtc, spent: true);

    private static DateTimeOffset Normalise(DateTimeOffset instant) => instant.ToUniversalTime();

    private void Settle(QuotaReservationStatus to, DateTimeOffset nowUtc, bool spent)
    {
        if (!IsOutstanding)
        {
            throw new QuotaLedgerException(
                $"Reservation {Id} for receipt {ReceiptId} is already {Status} and cannot become "
                + $"{to}.");
        }

        Status = to;

        if (spent)
        {
            CompletedAtUtc = Normalise(nowUtc);
        }
    }
}
