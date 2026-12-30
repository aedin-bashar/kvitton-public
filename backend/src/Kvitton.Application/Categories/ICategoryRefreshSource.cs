using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Categories;

public interface ICategoryRefreshSource
{
    public Task<IReadOnlyList<Merchant>> ListMerchantsAsync(IReadOnlyCollection<MerchantId> ids, CancellationToken cancellationToken);
    public Task<Guid?> FindNextOwnerAsync(CancellationToken cancellationToken);
    public Task<IReadOnlyList<Receipt>> ListPendingAsync(Guid userId, int limit, CancellationToken cancellationToken);
}
