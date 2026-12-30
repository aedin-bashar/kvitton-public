using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Merchants;

internal sealed class MerchantDirectory : IMerchantDirectory
{
    private readonly IMerchantRepository _merchants;

    public MerchantDirectory(IMerchantRepository merchants)
    {
        ArgumentNullException.ThrowIfNull(merchants);

        _merchants = merchants;
    }

    public async Task<Merchant> ResolveAsync(
        MerchantName name,
        ExtractedMerchantAddress? address,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        var merchant = await _merchants
            .FindByKeyAsync(name.NormalisedKey, cancellationToken)
            .ConfigureAwait(false);

        if (merchant is null)
        {
            merchant = Merchant.FirstSeen(name, nowUtc);

            _merchants.Add(merchant);
        }

        if (address is not null)
        {
            _ = CountryCode.TryFrom(address.CountryCode, out var country);

            merchant.DescribeAddress(
                address.StreetAddress,
                address.PostalCode,
                address.City,
                country);
        }

        return merchant;
    }
}
