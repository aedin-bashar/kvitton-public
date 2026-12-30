using Kvitton.Application.Common;
using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;

namespace Kvitton.Application.Admin;

public interface IAdminSettingsStore
{
    public Task<AdminSettings> ReadAsync(CancellationToken cancellationToken = default);

    public Task StageAsync(
        AdminSettings settings,
        Guid updatedByUserId,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default);
}

public sealed record AdminSettings(
    bool SignupOpen,
    int DefaultUserMonthlyPages,
    string MaintenanceBannerText);
