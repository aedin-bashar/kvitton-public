namespace Kvitton.Application.Insights;

public enum HomeCityAvailability
{
    Available = 0,

    NotSet = 1,

    NotYetLocated = 2,
}

public sealed record HomeLocation(
    string City,
    string CountryCode,
    decimal Latitude,
    decimal Longitude);

public sealed record HomeLocationLookup
{
    private HomeLocationLookup(
        HomeCityAvailability availability,
        HomeLocation? location,
        string? unlocatedCity)
    {
        Availability = availability;
        Location = location;
        UnlocatedCity = unlocatedCity;
    }

    public HomeCityAvailability Availability { get; }

    public HomeLocation? Location { get; }

    public string? UnlocatedCity { get; }

    public bool IsAvailable => Location is not null;

    public static HomeLocationLookup Available(HomeLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);

        return new HomeLocationLookup(HomeCityAvailability.Available, location, unlocatedCity: null);
    }

    public static HomeLocationLookup NotSet { get; } =
        new(HomeCityAvailability.NotSet, location: null, unlocatedCity: null);

    public static HomeLocationLookup NotYetLocated(string city)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(city);

        return new HomeLocationLookup(HomeCityAvailability.NotYetLocated, location: null, city);
    }
}
