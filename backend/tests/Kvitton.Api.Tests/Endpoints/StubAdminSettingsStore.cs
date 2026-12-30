using Kvitton.Application.Admin;

namespace Kvitton.Api.Tests.Endpoints;

internal sealed class StubAdminSettingsStore : IAdminSettingsStore
{
    public AdminSettings Settings { get; set; } = new(SignupOpen: true, DefaultUserMonthlyPages: 25, MaintenanceBannerText: string.Empty);

    public Task<AdminSettings> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Settings);

    public Task StageAsync(
        AdminSettings settings,
        Guid updatedByUserId,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Not used by the register endpoint.");
}
