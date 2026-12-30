using Kvitton.Domain.Quotas;

namespace Kvitton.Application.Quotas;

public enum QuotaPeriodRenewalOutcome
{
    AlreadyOpen = 0,

    Opened = 1,
}

public sealed record QuotaPeriodRenewal(QuotaPeriodRenewalOutcome Outcome, string PeriodKey)
{
    public bool WasOpened => Outcome is QuotaPeriodRenewalOutcome.Opened;
}

public interface IQuotaPeriodRenewalService
{
    public Task<QuotaPeriodRenewal> EnsureCurrentPeriodAsync(
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default);
}
