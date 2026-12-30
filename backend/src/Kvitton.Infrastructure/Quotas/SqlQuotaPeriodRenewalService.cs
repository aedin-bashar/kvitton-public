using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;
using Kvitton.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Quotas;

public sealed class SqlQuotaPeriodRenewalService : IQuotaPeriodRenewalService
{
    internal const int MaxAttempts = 2;

    private readonly KvittonDbContext _context;
    private readonly IQuotaPeriodCalculator _calendar;
    private readonly ReceiptAnalysisQuotaOptions _limits;
    private readonly ILogger<SqlQuotaPeriodRenewalService> _logger;

    public SqlQuotaPeriodRenewalService(
        KvittonDbContext context,
        IQuotaPeriodCalculator calendar,
        IOptions<ReceiptAnalysisQuotaOptions> limits,
        ILogger<SqlQuotaPeriodRenewalService> logger)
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

    public async Task<QuotaPeriodRenewal> EnsureCurrentPeriodAsync(
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        var periodKey = _calendar.PeriodKeyAt(nowUtc);

        for (var attempt = 1; ; attempt++)
        {
            var open = await _context.AnalysisQuotaPeriods
                .AnyAsync(period => period.PeriodKey == periodKey, cancellationToken)
                .ConfigureAwait(false);

            if (open)
            {
                return new QuotaPeriodRenewal(QuotaPeriodRenewalOutcome.AlreadyOpen, periodKey);
            }

            AnalysisQuotaPeriod? opened = null;

            try
            {
                opened = AnalysisQuotaPeriod.Open(
                    Guid.NewGuid(),
                    periodKey,
                    _limits.MonthlyPageLimit,
                    nowUtc);

                _context.AnalysisQuotaPeriods.Add(opened);

                await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                _logger.LogInformation(
                    "Opened quota period {PeriodKey} with {LimitPages} page(s).",
                    periodKey,
                    _limits.MonthlyPageLimit);

                return new QuotaPeriodRenewal(QuotaPeriodRenewalOutcome.Opened, periodKey);
            }
            catch (Exception exception)
                when (attempt < MaxAttempts && QuotaReservationAttempt.IsContention(exception))
            {
                _logger.LogDebug(
                    exception,
                    "Quota period {PeriodKey} was opened by another caller. Reading it again.",
                    periodKey);
            }
            finally
            {
                Detach(opened);
            }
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
