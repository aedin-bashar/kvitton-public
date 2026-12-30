using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;
using Kvitton.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kvitton.Infrastructure.Quotas;

public sealed class SqlQuotaPeriodExhaustionService : IQuotaPeriodExhaustionService
{
    internal const int MaxAttempts = SqlQuotaReservationService.MaxAttempts;

    private readonly KvittonDbContext _context;
    private readonly ILogger<SqlQuotaPeriodExhaustionService> _logger;

    public SqlQuotaPeriodExhaustionService(
        KvittonDbContext context,
        ILogger<SqlQuotaPeriodExhaustionService> logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(logger);

        _context = context;
        _logger = logger;
    }

    public async Task<QuotaPeriodExhaustion> RecordProviderExhaustionAsync(
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        QuotaPeriodKey.Require(periodKey, nameof(periodKey));

        for (var attempt = 1; ; attempt++)
        {
            AnalysisQuotaPeriod? period = null;

            try
            {
                period = await _context.AnalysisQuotaPeriods
                    .SingleOrDefaultAsync(p => p.PeriodKey == periodKey, cancellationToken)
                    .ConfigureAwait(false);

                if (period is null)
                {
                    throw new QuotaLedgerException(
                        $"The provider reported quota exhaustion for {periodKey} and there is no "
                        + "ledger row for that month to record it on.");
                }

                if (period.ProviderReportedExhausted)
                {
                    return new QuotaPeriodExhaustion(WasFirstReport: false, periodKey);
                }

                period.RecordProviderExhaustion(nowUtc);

                await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                _logger.LogWarning(
                    "The provider reported the free tier spent for {PeriodKey} at {ExhaustedAtUtc}. "
                    + "No further analysis requests will be sent until the period renews.",
                    periodKey,
                    nowUtc);

                return new QuotaPeriodExhaustion(WasFirstReport: true, periodKey);
            }
            catch (Exception exception)
                when (attempt < MaxAttempts && QuotaReservationAttempt.IsContention(exception))
            {
                _logger.LogInformation(
                    exception,
                    "Closing quota period {PeriodKey} was contended on attempt {Attempt} of "
                    + "{MaxAttempts}. Retrying.",
                    periodKey,
                    attempt,
                    MaxAttempts);
            }
            finally
            {
                Detach(period);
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
