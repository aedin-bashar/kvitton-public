using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Quotas;

internal sealed record QuotaReservationDecision(
    QuotaReservationResult Result,
    AnalysisQuotaReservation? Reservation);

internal static class QuotaReservationAttempt
{
    private const int DeadlockVictim = 1205;

    private const int DuplicateKeyInUniqueIndex = 2601;

    private const int UniqueConstraintViolation = 2627;

    internal static QuotaReservationDecision Decide(
        AnalysisQuotaPeriod period,
        UserQuotaUsage usage,
        ReceiptId receiptId,
        Guid userId,
        int pages,
        int defaultUserMonthlyPages,
        Guid reservationId,
        DateTimeOffset nowUtc,
        bool enforceLimits = true)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(usage);

        if (!string.Equals(period.PeriodKey, usage.PeriodKey, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"The period is {period.PeriodKey} and the user's usage row is {usage.PeriodKey}. "
                + "A reservation takes one page out of one month and charges it against that same "
                + "month's cap.",
                nameof(usage));
        }

        if (!enforceLimits)
        {
            period.ReserveWithoutLimit(pages, nowUtc);
            usage.ReserveWithoutLimit(pages, nowUtc);
        }
        else if (!period.TryReserve(pages, nowUtc))
        {
            return new QuotaReservationDecision(
                QuotaReservationResult.GlobalQuotaExhausted(period.PeriodKey),
                Reservation: null);
        }

        else if (!usage.TryReserve(pages, defaultUserMonthlyPages, nowUtc))
        {
            return new QuotaReservationDecision(
                QuotaReservationResult.UserCapReached(period.PeriodKey),
                Reservation: null);
        }

        var reservation = AnalysisQuotaReservation.Reserve(
            reservationId,
            receiptId,
            userId,
            period.PeriodKey,
            pages,
            nowUtc);

        return new QuotaReservationDecision(
            QuotaReservationResult.Reserved(reservationId, period.PeriodKey, pages),
            reservation);
    }

    internal static bool IsContention(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is DbUpdateConcurrencyException)
        {
            return true;
        }

        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is not SqlException sql)
            {
                continue;
            }

            foreach (SqlError error in sql.Errors)
            {
                if (error.Number is DeadlockVictim
                    or DuplicateKeyInUniqueIndex
                    or UniqueConstraintViolation)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
