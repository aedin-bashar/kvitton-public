using Kvitton.Domain.Quotas;

namespace Kvitton.Application.Quotas;

public interface IUserQuotaUsageStore
{
    public Task<UserQuotaUsage> FindOrOpenAsync(
        Guid userId,
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default);
}
