using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Insights;

public sealed record GetPlacesInsights(Guid UserId, DateOnly? From = null, DateOnly? To = null) : IRequest<Result<PlacesInsightsView>>;

public static class HomeAreaBoundary
{
    public const double Kilometres = 15.0;
}

public enum DistanceBand
{
    HomeArea = 0,

    Nearby = 1,

    Regional = 2,

    FarAfield = 3,
}

public sealed record PlacesInsightsView(
    string? CurrencyCode,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutMerchant,
    int ReceiptsWithoutCoordinates,
    int ReceiptsWithoutCity,
    int MerchantCount,
    int MappedMerchantCount,
    IReadOnlyList<PlacePin> Pins,
    IReadOnlyList<VisitedPlace> Cities,
    HomeCityAvailability HomeAvailability,
    string? UnlocatedHomeCity,
    IReadOnlyList<DistanceBandTally> DistanceFromHome);

public sealed record PlacePin(
    MerchantId MerchantId,
    string? Name,
    string? City,
    string? CountryCode,
    decimal Latitude,
    decimal Longitude,
    decimal TotalSpent,
    int Visits,
    DateOnly? FirstVisit,
    DateOnly? LastVisit,
    double? DistanceFromHomeKm);

public sealed record VisitedPlace(
    string City,
    string? CountryCode,
    int MerchantCount,
    int ReceiptCount,
    decimal TotalSpent,
    DateOnly? FirstVisit,
    DateOnly? LastVisit);

public sealed record DistanceBandTally(
    DistanceBand Band,
    double MinKm,
    double? MaxKm,
    int ReceiptCount,
    int MerchantCount,
    decimal TotalSpent);
