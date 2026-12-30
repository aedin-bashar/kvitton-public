using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Merchants;

public interface IMerchantRepository
{
    public Task<Merchant?> FindByKeyAsync(
        string normalisedKey,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<Merchant>> ListByIdsAsync(
        IReadOnlyCollection<MerchantId> ids,
        CancellationToken cancellationToken = default);

    public void Add(Merchant merchant);

    public Task<IReadOnlyList<Merchant>> FindPendingGeocodingAsync(
        int batchSize,
        CancellationToken cancellationToken = default);
}
