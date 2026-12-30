using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Merchants;

public interface IMerchantDirectory
{
    public Task<Merchant> ResolveAsync(
        MerchantName name,
        ExtractedMerchantAddress? address,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default);
}
