namespace Kvitton.Application.Geocoding;

public enum GeocodeOutcome
{
    Success = 0,

    NotFound = 1,

    Failed = 2,
}

public sealed record GeocodeResult
{
    private GeocodeResult(
        GeocodeOutcome outcome,
        decimal? latitude,
        decimal? longitude,
        string? errorDetail)
    {
        Outcome = outcome;
        Latitude = latitude;
        Longitude = longitude;
        ErrorDetail = errorDetail;
    }

    public GeocodeOutcome Outcome { get; }

    public decimal? Latitude { get; }

    public decimal? Longitude { get; }

    public string? ShopStreet { get; private init; }

    public string? ShopPostalCode { get; private init; }

    public string? ShopTown { get; private init; }

    public string? ErrorDetail { get; }

    public bool IsSuccess => Outcome is GeocodeOutcome.Success;

    public static GeocodeResult Success(decimal latitude, decimal longitude, string? shopStreet = null) =>
        new(GeocodeOutcome.Success, latitude, longitude, errorDetail: null) { ShopStreet = shopStreet };

    public static GeocodeResult ShopFound(
        decimal latitude, decimal longitude, string? street, string? postalCode, string town) =>
        Success(latitude, longitude, street) with { ShopPostalCode = postalCode, ShopTown = town };

    public static GeocodeResult NotFound() =>
        new(GeocodeOutcome.NotFound, latitude: null, longitude: null, errorDetail: null);

    public static GeocodeResult Failed(string? errorDetail = null) =>
        new(GeocodeOutcome.Failed, latitude: null, longitude: null, errorDetail);

    public override string ToString() =>
        IsSuccess ? $"Success({Latitude}, {Longitude})" : $"{Outcome}({ErrorDetail ?? "no detail"})";
}
