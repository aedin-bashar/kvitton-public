using Kvitton.Domain.Quotas;

namespace Kvitton.Application.Quotas;

public sealed record QuotaPeriodExhaustion(bool WasFirstReport, string PeriodKey);

public interface IQuotaPeriodExhaustionService
{
    public Task<QuotaPeriodExhaustion> RecordProviderExhaustionAsync(
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default);
}
