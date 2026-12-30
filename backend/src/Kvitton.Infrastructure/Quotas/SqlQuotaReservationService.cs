using System.Data;
using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Quotas;

public sealed class SqlQuotaReservationService : IQuotaReservationService
{
    internal const int MaxAttempts = 4;

    private readonly KvittonDbContext _context;
    private readonly IQuotaPeriodCalculator _calendar;
    private readonly ReceiptAnalysisQuotaOptions _limits;
    private readonly ILogger<SqlQuotaReservationService> _logger;

    public SqlQuotaReservationService(
        KvittonDbContext context,
        IQuotaPeriodCalculator calendar,
        IOptions<ReceiptAnalysisQuotaOptions> limits,
        ILogger<SqlQuotaReservationService> logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(logger);

        _context = context;
        _calendar = calendar;
        _limits = limits.Value;
        _logger = logger;
    }

    public async Task<QuotaReservationResult> ReserveAsync(
        ReceiptId receiptId,
        Guid userId,
        int pages,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (receiptId == default)
        {
            throw new ArgumentException("A reservation must name a receipt.", nameof(receiptId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A reservation must belong to a user.", nameof(userId));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(pages, 1);

        var periodKey = _calendar.PeriodKeyAt(nowUtc);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await AttemptAsync(receiptId, userId, pages, periodKey, nowUtc, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
                when (attempt < MaxAttempts && QuotaReservationAttempt.IsContention(exception))
            {
                _logger.LogInformation(
                    exception,
                    "Quota reservation for receipt {ReceiptId} in {PeriodKey} was contended on "
                    + "attempt {Attempt} of {MaxAttempts}. Retrying.",
                    receiptId,
                    periodKey,
                    attempt,
                    MaxAttempts);
            }
            catch (Exception exception) when (QuotaReservationAttempt.IsContention(exception))
            {
                _logger.LogWarning(
                    exception,
                    "Quota reservation for receipt {ReceiptId} in {PeriodKey} was still contended "
                    + "after {MaxAttempts} attempts. No page was taken.",
                    receiptId,
                    periodKey,
                    MaxAttempts);

                return QuotaReservationResult.Contended(periodKey);
            }
        }
    }

    public async Task<bool> SettleAsync(
        Guid reservationId,
        QuotaSettlement settlement,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (reservationId == Guid.Empty)
        {
            throw new ArgumentException(
                "A settlement must name the reservation it settles.",
                nameof(reservationId));
        }

        if (!Enum.IsDefined(settlement))
        {
            throw new ArgumentOutOfRangeException(
                nameof(settlement),
                settlement,
                "A held page is completed, released, or marked uncertain.");
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await SettleAttemptAsync(
                        reservationId,
                        settlement,
                        nowUtc,
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
                when (attempt < MaxAttempts && QuotaReservationAttempt.IsContention(exception))
            {
                _logger.LogInformation(
                    exception,
                    "Settling reservation {ReservationId} as {Settlement} was contended on attempt "
                    + "{Attempt} of {MaxAttempts}. Retrying.",
                    reservationId,
                    settlement,
                    attempt,
                    MaxAttempts);
            }
        }
    }

    public async Task<ReceiptPageReservation?> FindLatestForReceiptAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default)
    {
        if (receiptId == default)
        {
            throw new ArgumentException(
                "A ledger lookup must name a receipt.",
                nameof(receiptId));
        }

        return await _context.AnalysisQuotaReservations
            .AsNoTracking()
            .Where(reservation => reservation.ReceiptId == receiptId)

            .OrderByDescending(reservation => reservation.ReservedAtUtc)
            .ThenByDescending(reservation => reservation.Id)
            .Select(reservation => new ReceiptPageReservation(reservation.Id, reservation.Status))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<bool> SettleAttemptAsync(
        Guid reservationId,
        QuotaSettlement settlement,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        AnalysisQuotaReservation? reservation = null;
        AnalysisQuotaPeriod? period = null;
        UserQuotaUsage? usage = null;

        await using var transaction = await _context.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            .ConfigureAwait(false);

        try
        {
            reservation = await _context.AnalysisQuotaReservations
                .SingleOrDefaultAsync(r => r.Id == reservationId, cancellationToken)
                .ConfigureAwait(false);

            if (reservation is null || !reservation.IsOutstanding)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);

                return false;
            }

            period = await _context.AnalysisQuotaPeriods
                .SingleOrDefaultAsync(
                    p => p.PeriodKey == reservation.PeriodKey,
                    cancellationToken)
                .ConfigureAwait(false);

            usage = await _context.UserQuotaUsages
                .SingleOrDefaultAsync(
                    u => u.UserId == reservation.UserId && u.PeriodKey == reservation.PeriodKey,
                    cancellationToken)
                .ConfigureAwait(false);

            if (period is null || usage is null)
            {
                throw new QuotaLedgerException(
                    $"Reservation {reservationId} holds {reservation.PageCount} page(s) in "
                    + $"{reservation.PeriodKey} and the "
                    + $"{(period is null ? "period" : "user")} row it was taken from is missing.");
            }

            var pages = reservation.PageCount;

            switch (settlement)
            {
                case QuotaSettlement.Completed:
                    reservation.Complete(nowUtc);
                    period.CompleteReservation(pages, nowUtc);
                    usage.CompleteReservation(pages, nowUtc);
                    break;

                case QuotaSettlement.Released:
                    reservation.Release(nowUtc);
                    period.ReleaseReservation(pages, nowUtc);
                    usage.ReleaseReservation(pages, nowUtc);
                    break;

                case QuotaSettlement.Uncertain:
                    reservation.MarkUncertain(nowUtc);
                    period.CompleteReservation(pages, nowUtc);
                    usage.CompleteReservation(pages, nowUtc);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(settlement),
                        settlement,
                        "A held page is completed, released, or marked uncertain.");
            }

            await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return true;
        }
        finally
        {
            Detach(reservation);
            Detach(period);
            Detach(usage);
        }
    }

    private async Task<QuotaReservationResult> AttemptAsync(
        ReceiptId receiptId,
        Guid userId,
        int pages,
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        AnalysisQuotaPeriod? period = null;
        UserQuotaUsage? usage = null;
        AnalysisQuotaReservation? reservation = null;

        await using var transaction = await _context.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            .ConfigureAwait(false);

        try
        {
            period = await _context.AnalysisQuotaPeriods
                .SingleOrDefaultAsync(p => p.PeriodKey == periodKey, cancellationToken)
                .ConfigureAwait(false);

            if (period is null)
            {
                period = AnalysisQuotaPeriod.Open(
                    Guid.NewGuid(),
                    periodKey,
                    _limits.MonthlyPageLimit,
                    nowUtc);

                _context.AnalysisQuotaPeriods.Add(period);
            }

            usage = await _context.UserQuotaUsages
                .SingleOrDefaultAsync(
                    u => u.UserId == userId && u.PeriodKey == periodKey,
                    cancellationToken)
                .ConfigureAwait(false);

            if (usage is null)
            {
                usage = UserQuotaUsage.Open(Guid.NewGuid(), userId, periodKey, nowUtc);

                _context.UserQuotaUsages.Add(usage);
            }

            var decision = QuotaReservationAttempt.Decide(
                period,
                usage,
                receiptId,
                userId,
                pages,
                _limits.DefaultUserMonthlyPages,
                Guid.NewGuid(),
                nowUtc,
                _limits.EnforceLimits);

            reservation = decision.Reservation;

            if (reservation is null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);

                return decision.Result;
            }

            _context.AnalysisQuotaReservations.Add(reservation);

            await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return decision.Result;
        }
        finally
        {
            Detach(period);
            Detach(usage);
            Detach(reservation);
        }
    }

    private void Detach<T>(T? entity)
        where T : class
    {
        if (entity is null)
        {
            return;
        }

        var entry = _context.Entry(entity);

        if (entry.State is not EntityState.Detached)
        {
            entry.State = EntityState.Detached;
        }
    }
}
