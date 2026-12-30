using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Insights;

internal sealed class GetTripsHandler : IRequestHandler<GetTrips, Result<TripsInsightsView>>
{
    private const int MaxGapDays = 2;

    private readonly IPlacesInsightsReadModel _places;
    private readonly IMerchantRepository _merchants;
    private readonly IHomeLocationReader _home;

    public GetTripsHandler(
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

    public async Task<Result<TripsInsightsView>> HandleAsync(
        GetTrips request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var home = await _home
            .FindAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (home.Location is not { } origin)
        {
            return new TripsInsightsView(home.Availability, home.UnlocatedCity, []);
        }

        var rows = await _places
            .ReadAsync(request.UserId, cancellationToken, request.From, request.To)
            .ConfigureAwait(false);

        var dated = rows
            .Where(row => row.MerchantId is not null && row.Date is not null)
            .ToArray();

        var directory = (await _merchants
                .ListByIdsAsync(
                    [.. dated.Select(row => row.MerchantId!.Value).Distinct()],
                    cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(merchant => merchant.Id);

        var away = AwayVisits(dated, directory, origin);

        return new TripsInsightsView(HomeCityAvailability.Available, UnlocatedHomeCity: null, Trips(away));
    }

    private sealed record AwayVisit(
        string City,
        string? CountryCode,
        DateOnly Date,
        decimal Total,
        string? CurrencyCode,
        double DistanceFromHomeKm);

    private static IReadOnlyList<AwayVisit> AwayVisits(
        IReadOnlyList<PlaceReceiptRow> dated,
        IReadOnlyDictionary<MerchantId, Merchant> directory,
        HomeLocation origin) =>
    [
        .. dated
            .Select(row => (row, merchant: Resolve(directory, row.MerchantId!.Value)))
            .Where(entry => entry.merchant is { City: not null, Latitude: not null, Longitude: not null })
            .Select(entry =>
            {
                var merchant = entry.merchant!;

                var distance = GeoDistance.Kilometres(
                    origin.Latitude,
                    origin.Longitude,
                    merchant.Latitude!.Value,
                    merchant.Longitude!.Value);

                return new AwayVisit(
                    merchant.City!,
                    merchant.Country?.Value,
                    entry.row.Date!.Value,
                    entry.row.Total ?? decimal.Zero,
                    entry.row.CurrencyCode,
                    distance);
            })
            .Where(visit => visit.DistanceFromHomeKm >= HomeAreaBoundary.Kilometres),
    ];

    private static Merchant? Resolve(IReadOnlyDictionary<MerchantId, Merchant> directory, MerchantId merchantId) =>
        directory.TryGetValue(merchantId, out var merchant) ? merchant : null;

    private static IReadOnlyList<Trip> Trips(IReadOnlyList<AwayVisit> away) =>
    [
        .. away
            .GroupBy(visit => visit.City, StringComparer.OrdinalIgnoreCase)
            .SelectMany(city => Cluster([.. city.OrderBy(visit => visit.Date)])
                .Select(run => new Trip(
                    DisplayName(city),
                    city.Select(visit => visit.CountryCode).FirstOrDefault(code => code is not null),
                    run[0].Date,
                    run[^1].Date,
                    run.Count,
                    run.Sum(visit => visit.Total),
                    ItemLines.SingleCurrency(run.Select(visit => visit.CurrencyCode)),
                    run.Average(visit => visit.DistanceFromHomeKm))))
            .OrderByDescending(trip => trip.StartDate)
            .ThenBy(trip => trip.City, StringComparer.Ordinal),
    ];

    private static string DisplayName(IEnumerable<AwayVisit> visits) =>
        visits
            .Select(visit => visit.City)
            .OrderBy(city => city.Count(char.IsUpper))
            .ThenBy(city => city, StringComparer.Ordinal)
            .First();

    private static IReadOnlyList<IReadOnlyList<AwayVisit>> Cluster(IReadOnlyList<AwayVisit> sorted)
    {
        List<List<AwayVisit>> clusters = [];

        foreach (var visit in sorted)
        {
            var current = clusters.Count == 0 ? null : clusters[^1];

            if (current is not null && visit.Date.DayNumber - current[^1].Date.DayNumber <= MaxGapDays)
            {
                current.Add(visit);
            }
            else
            {
                clusters.Add([visit]);
            }
        }

        return clusters;
    }
}
