using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Insights;

public sealed record GetTrips(Guid UserId, DateOnly? From = null, DateOnly? To = null) : IRequest<Result<TripsInsightsView>>;

public sealed record TripsInsightsView(
    HomeCityAvailability HomeAvailability,
    string? UnlocatedHomeCity,
    IReadOnlyList<Trip> Trips);

public sealed record Trip(
    string City,
    string? CountryCode,
    DateOnly StartDate,
    DateOnly EndDate,
    int ReceiptCount,
    decimal TotalSpent,
    string? CurrencyCode,
    double DistanceFromHomeKm);
