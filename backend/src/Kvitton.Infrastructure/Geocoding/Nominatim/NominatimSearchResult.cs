using System.Text.Json.Serialization;

namespace Kvitton.Infrastructure.Geocoding.Nominatim;

internal sealed record NominatimSearchResult(
    [property: JsonPropertyName("lat")] string? Latitude,
    [property: JsonPropertyName("lon")] string? Longitude,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("category")] string? Category,
    [property: JsonPropertyName("address")] NominatimAddress? Address);

internal sealed record NominatimAddress(
    [property: JsonPropertyName("road")] string? Road,
    [property: JsonPropertyName("house_number")] string? HouseNumber,
    [property: JsonPropertyName("postcode")] string? PostalCode,
    [property: JsonPropertyName("city")] string? City,
    [property: JsonPropertyName("town")] string? Town,
    [property: JsonPropertyName("village")] string? Village,
    [property: JsonPropertyName("country_code")] string? CountryCode);
