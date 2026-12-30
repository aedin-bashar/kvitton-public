using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Admin;

public interface IAdminMerchantStore
{
    public Task<Merchant?> FindAsync(
        MerchantId merchantId,
        CancellationToken cancellationToken = default);

    public Task<MerchantMergeCounts> MergeAsync(
        Merchant survivor,
        Merchant duplicate,
        CancellationToken cancellationToken = default);
}

public sealed record MerchantMergeCounts(int ReceiptsRepointed, int RulesRepointed);
