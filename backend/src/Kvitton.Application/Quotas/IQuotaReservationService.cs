using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Quotas;

public enum QuotaReservationOutcome
{
    Reserved = 0,

    GlobalQuotaExhausted = 1,

    UserCapReached = 2,

    Contended = 3,
}

public sealed record QuotaReservationResult
{
    private QuotaReservationResult(
        QuotaReservationOutcome outcome,
        Guid reservationId,
        string periodKey,
        int pageCount)
    {
        Outcome = outcome;
        ReservationId = reservationId;
        PeriodKey = QuotaPeriodKey.Require(periodKey, nameof(periodKey));
        PageCount = pageCount;
    }

    public QuotaReservationOutcome Outcome { get; }

    public Guid ReservationId { get; }

    public string PeriodKey { get; }

    public int PageCount { get; }

    public bool IsReserved => Outcome is QuotaReservationOutcome.Reserved;

    public static QuotaReservationResult Reserved(Guid reservationId, string periodKey, int pageCount)
    {
        if (reservationId == Guid.Empty)
        {
            throw new ArgumentException(
                "A reserved page names the reservation that holds it.",
                nameof(reservationId));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(pageCount, 1);

        return new QuotaReservationResult(
            QuotaReservationOutcome.Reserved,
            reservationId,
            periodKey,
            pageCount);
    }

    public static QuotaReservationResult GlobalQuotaExhausted(string periodKey) =>
        new(QuotaReservationOutcome.GlobalQuotaExhausted, Guid.Empty, periodKey, 0);

    public static QuotaReservationResult UserCapReached(string periodKey) =>
        new(QuotaReservationOutcome.UserCapReached, Guid.Empty, periodKey, 0);

    public static QuotaReservationResult Contended(string periodKey) =>
        new(QuotaReservationOutcome.Contended, Guid.Empty, periodKey, 0);

    public override string ToString() =>
        IsReserved
            ? $"Reserved({PageCount} page(s) in {PeriodKey}, {ReservationId})"
            : $"{Outcome}({PeriodKey})";
}

public enum QuotaSettlement
{
    Completed = 0,

    Released = 1,

    Uncertain = 2,
}

public sealed record ReceiptPageReservation(Guid Id, QuotaReservationStatus Status)
{
    public bool IsOutstanding => Status is QuotaReservationStatus.Reserved;
}

public interface IQuotaReservationService
{
    public Task<QuotaReservationResult> ReserveAsync(
        ReceiptId receiptId,
        Guid userId,
        int pages,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default);

    public Task<bool> SettleAsync(
        Guid reservationId,
        QuotaSettlement settlement,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default);

    public Task<ReceiptPageReservation?> FindLatestForReceiptAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default);
}
