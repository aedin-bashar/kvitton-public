using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;
using Kvitton.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kvitton.Infrastructure.Quotas;

public sealed class SqlUserQuotaUsageStore : IUserQuotaUsageStore
{
    internal const int MaxAttempts = SqlQuotaReservationService.MaxAttempts;

    private readonly KvittonDbContext _context;
    private readonly ILogger<SqlUserQuotaUsageStore> _logger;

    public SqlUserQuotaUsageStore(KvittonDbContext context, ILogger<SqlUserQuotaUsageStore> logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(logger);

        _context = context;
        _logger = logger;
    }

    public async Task<UserQuotaUsage> FindOrOpenAsync(
        Guid userId,
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A quota usage row must belong to a user.", nameof(userId));
        }

        for (var attempt = 1; ; attempt++)
        {
            var usage = await _context.UserQuotaUsages
                .SingleOrDefaultAsync(
                    row => row.UserId == userId && row.PeriodKey == periodKey,
                    cancellationToken)
                .ConfigureAwait(false);

            if (usage is not null)
            {
                return usage;
            }

            usage = UserQuotaUsage.Open(Guid.NewGuid(), userId, periodKey, nowUtc);
            _context.UserQuotaUsages.Add(usage);

            try
            {
                await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                return usage;
            }
            catch (Exception exception)
                when (attempt < MaxAttempts && QuotaReservationAttempt.IsContention(exception))
            {
                Detach(usage);

                _logger.LogInformation(
                    exception,
                    "Opening the quota-usage row for {UserId} in {PeriodKey} was contended on "
                    + "attempt {Attempt} of {MaxAttempts}. Retrying.",
                    userId,
                    periodKey,
                    attempt,
                    MaxAttempts);
            }
        }
    }

    private void Detach(UserQuotaUsage usage)
    {
        var entry = _context.Entry(usage);

        if (entry.State is not EntityState.Detached)
        {
            entry.State = EntityState.Detached;
        }
    }
}
