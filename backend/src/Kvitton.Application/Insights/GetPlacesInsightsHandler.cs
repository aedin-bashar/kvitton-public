using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Insights;

internal sealed class GetPlacesInsightsHandler
    : IRequestHandler<GetPlacesInsights, Result<PlacesInsightsView>>
{
    private static readonly (DistanceBand Band, double MinKm, double? MaxKm)[] Bands =
    [
        (DistanceBand.HomeArea, 0.0, HomeAreaBoundary.Kilometres),
        (DistanceBand.Nearby, HomeAreaBoundary.Kilometres, 75.0),
        (DistanceBand.Regional, 75.0, 300.0),
        (DistanceBand.FarAfield, 300.0, null),
    ];

    private readonly IPlacesInsightsReadModel _places;
    private readonly IMerchantRepository _merchants;
    private readonly IHomeLocationReader _home;

    public GetPlacesInsightsHandler(
        IPlacesInsightsReadModel places,
        IMerchantRepository merchants,
        IHomeLocationReader home)
    {
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(merchants);
        ArgumentNullException.ThrowIfNull(home);

        _places = places;
        _merchants = merchants;
        _home = home;
    }

    public async Task<Result<PlacesInsightsView>> HandleAsync(
        GetPlacesInsights request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rows = await _places
            .ReadAsync(request.UserId, cancellationToken, request.From, request.To)
            .ConfigureAwait(false);

        var home = await _home
            .FindAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        var located = rows.Where(row => row.MerchantId is not null).ToArray();

        var directory = (await _merchants
                .ListByIdsAsync(
                    [.. located.Select(row => row.MerchantId!.Value).Distinct()],
                    cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(merchant => merchant.Id);

        var shops = Shops(located, directory);
        var pins = Pins(shops, home.Location);

        return new PlacesInsightsView(
            ItemLines.SingleCurrency(rows.Select(row => row.CurrencyCode)),
            rows.Sum(row => row.Total ?? decimal.Zero),
            rows.Count,
            rows.Count(row => row.MerchantId is null),
            located.Count(row => Coordinates(directory, row.MerchantId!.Value) is null),
            located.Count(row => City(directory, row.MerchantId!.Value) is null),
            shops.Count,
            shops.Count(shop => shop.Coordinates is not null),
            pins,
            Cities(shops),
            home.Availability,
            home.UnlocatedCity,
            Distribution(pins, home.Location));
    }

    private static IReadOnlyList<ShopVisits> Shops(
        IReadOnlyList<PlaceReceiptRow> located,
        IReadOnlyDictionary<MerchantId, Merchant> directory) =>
    [
        .. located
            .GroupBy(row => row.MerchantId!.Value)
            .Select(group =>
            {
                var dates = group
                    .Where(row => row.Date is not null)
                    .Select(row => row.Date!.Value)
                    .ToArray();

                directory.TryGetValue(group.Key, out var merchant);

                return new ShopVisits(
                    group.Key,
                    merchant?.CanonicalName,
                    merchant?.City,
                    merchant?.Country?.Value,
                    Coordinates(merchant),
                    group.Sum(row => row.Total ?? decimal.Zero),
                    group.Count(),
                    dates.Length == 0 ? null : dates.Min(),
                    dates.Length == 0 ? null : dates.Max());
            }),
    ];

    private static IReadOnlyList<PlacePin> Pins(
        IReadOnlyList<ShopVisits> shops,
        HomeLocation? home) =>
    [
        .. shops
            .Where(shop => shop.Coordinates is not null)
            .Select(shop => new PlacePin(
                shop.MerchantId,
                shop.Name,
                shop.City,
                shop.CountryCode,
                shop.Coordinates!.Value.Latitude,
                shop.Coordinates.Value.Longitude,
                shop.TotalSpent,
                shop.Visits,
                shop.FirstVisit,
                shop.LastVisit,
                home is null
                    ? null
                    : GeoDistance.Kilometres(
                        home.Latitude,
                        home.Longitude,
                        shop.Coordinates.Value.Latitude,
                        shop.Coordinates.Value.Longitude)))
            .OrderByDescending(pin => pin.TotalSpent)
            .ThenByDescending(pin => pin.Visits)
            .ThenBy(pin => pin.MerchantId.Value),
    ];

    private static IReadOnlyList<VisitedPlace> Cities(IReadOnlyList<ShopVisits> shops) =>
    [
        .. shops
            .Where(shop => shop.City is not null)
            .GroupBy(shop => shop.City!, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var firsts = group
                    .Where(shop => shop.FirstVisit is not null)
                    .Select(shop => shop.FirstVisit!.Value)
                    .ToArray();

                var lasts = group
                    .Where(shop => shop.LastVisit is not null)
                    .Select(shop => shop.LastVisit!.Value)
                    .ToArray();

                return new VisitedPlace(
                    group
                        .Select(shop => shop.City!)
                        .OrderBy(city => city.Count(char.IsUpper))
                        .ThenBy(city => city, StringComparer.Ordinal)
                        .First(),
                    group
                        .Select(shop => shop.CountryCode)
                        .FirstOrDefault(code => code is not null),
                    group.Count(),
                    group.Sum(shop => shop.Visits),
                    group.Sum(shop => shop.TotalSpent),
                    firsts.Length == 0 ? null : firsts.Min(),
                    lasts.Length == 0 ? null : lasts.Max());
            })
            .OrderByDescending(city => city.TotalSpent)
            .ThenBy(city => city.City, StringComparer.Ordinal),
    ];

    private static IReadOnlyList<DistanceBandTally> Distribution(
        IReadOnlyList<PlacePin> pins,
        HomeLocation? home)
    {
        if (home is null)
        {
            return [];
        }

        return
        [
            .. Bands.Select(band =>
            {
                var inBand = pins
                    .Where(pin => pin.DistanceFromHomeKm is { } distance
                        && distance >= band.MinKm
                        && (band.MaxKm is not { } max || distance < max))
                    .ToArray();

                return new DistanceBandTally(
                    band.Band,
                    band.MinKm,
                    band.MaxKm,
                    inBand.Sum(pin => pin.Visits),
                    inBand.Length,
                    inBand.Sum(pin => pin.TotalSpent));
            }),
        ];
    }

    private static (decimal Latitude, decimal Longitude)? Coordinates(Merchant? merchant) =>
        merchant is { Latitude: { } latitude, Longitude: { } longitude }
            ? (latitude, longitude)
            : null;

    private static (decimal Latitude, decimal Longitude)? Coordinates(
        IReadOnlyDictionary<MerchantId, Merchant> directory,
        MerchantId merchantId) =>
        directory.TryGetValue(merchantId, out var merchant) ? Coordinates(merchant) : null;

    private static string? City(
        IReadOnlyDictionary<MerchantId, Merchant> directory,
        MerchantId merchantId) =>
        directory.TryGetValue(merchantId, out var merchant) ? merchant.City : null;

    private sealed record ShopVisits(
        MerchantId MerchantId,
        string? Name,
        string? City,
        string? CountryCode,
        (decimal Latitude, decimal Longitude)? Coordinates,
        decimal TotalSpent,
        int Visits,
        DateOnly? FirstVisit,
        DateOnly? LastVisit);
}
