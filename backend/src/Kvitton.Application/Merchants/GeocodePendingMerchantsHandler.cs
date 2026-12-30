using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Geocoding;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Merchants;

internal sealed class GeocodePendingMerchantsHandler
    : IRequestHandler<GeocodePendingMerchants, Result<GeocodedMerchants>>
{
    internal const int BatchSize = 20;

    private readonly IMerchantRepository _merchants;
    private readonly IGeocoder _geocoder;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public GeocodePendingMerchantsHandler(
        IMerchantRepository merchants,
        IGeocoder geocoder,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(merchants);
        ArgumentNullException.ThrowIfNull(geocoder);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(clock);

        _merchants = merchants;
        _geocoder = geocoder;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<Result<GeocodedMerchants>> HandleAsync(
        GeocodePendingMerchants request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var pending = await _merchants
            .FindPendingGeocodingAsync(BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (pending.Count is 0)
        {
            return new GeocodedMerchants(0, 0, 0);
        }

        var succeeded = 0;
        var notFound = 0;
        var failed = 0;

        foreach (var merchant in pending)
        {
            merchant.StructureAddressForGeocoding();
            var query = GeocodeQuery.ForMerchant(merchant);

            // A postcode centroid or a repeated shop name cannot locate a specific shop.
            var result = query.ShopName is null
                    && (merchant.HasPostalOnlyAddress() || merchant.AddressOnlyRepeatsName())
                ? GeocodeResult.NotFound()
                : await _geocoder.GeocodeAsync(query, cancellationToken).ConfigureAwait(false);

            if (result.Outcome is GeocodeOutcome.NotFound && GeocodeQuery.ForShopSearch(merchant) is { } search)
            {
                result = await _geocoder.GeocodeAsync(search, cancellationToken).ConfigureAwait(false);
            }

            switch (result.Outcome)
            {
                case GeocodeOutcome.Success:
                    if (result.ShopTown is { } town)
                    {
                        // A complete address read from a receipt outranks the map's.
                        if (merchant is not { PostalCode: not null, City: not null, Address: not null })
                        {
                            merchant.CorrectAddress(
                                result.ShopStreet, result.ShopPostalCode, town, CountryCode.From("SE"));
                        }
                    }
                    else if (query.ShopName is not null)
                    {
                        merchant.CorrectAddress(result.ShopStreet, query.PostalCode, query.City, query.Country);
                    }

                    merchant.RecordGeocodeSuccess(
                        result.Latitude!.Value,
                        result.Longitude!.Value,
                        _clock.UtcNow);

                    succeeded++;

                    break;

                case GeocodeOutcome.NotFound:
                    merchant.RecordGeocodeNotFound(_clock.UtcNow);

                    notFound++;

                    break;

                default:
                    merchant.RecordGeocodeFailure();

                    failed++;

                    break;
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new GeocodedMerchants(succeeded, notFound, failed);
    }
}
