using Kvitton.Domain.Warranties;

namespace Kvitton.Application.Warranties;

public interface IWarrantyRepository
{
    public void Add(WarrantyTracking warranty);

    public Task<WarrantyTracking?> FindOwnedAsync(
        WarrantyTrackingId id,
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<WarrantyTracking>> ListForAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<WarrantyTracking>> ListPendingReminderAsync(
        Guid userId,
        DateOnly asOf,
        int leadDays,
        CancellationToken cancellationToken = default);

    public void Remove(WarrantyTracking warranty);
}
