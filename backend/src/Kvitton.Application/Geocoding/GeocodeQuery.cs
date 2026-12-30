using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Geocoding;

public sealed record GeocodeQuery
{
    private GeocodeQuery(string? street, string? postalCode, string? city, CountryCode? country)
    {
        Street = street;
        PostalCode = postalCode;
        City = city;
        Country = country;
    }

    public string? Street { get; }

    public string? PostalCode { get; }

    public string? City { get; }

    public CountryCode? Country { get; }

    public string? ShopName { get; private init; }

    /// <summary>A shop name that may include the town and branch, searched without a usable address.</summary>
    public string? ShopText { get; private init; }

    public static GeocodeQuery ForMerchant(Merchant merchant)
    {
        ArgumentNullException.ThrowIfNull(merchant);
        return merchant.PostalShop() is { } shop
            ? new GeocodeQuery(null, shop.Postal, shop.Town, CountryCode.From("SE")) { ShopName = shop.Name }
            : Create(merchant.Address, merchant.PostalCode, merchant.City, merchant.Country);
    }

    public static GeocodeQuery? ForShopSearch(Merchant merchant)
    {
        ArgumentNullException.ThrowIfNull(merchant);
        return merchant.ShopSearch() is { } shop
            ? new GeocodeQuery(null, shop.Postal, shop.Town, CountryCode.From("SE")) { ShopText = shop.Name }
            : null;
    }

    public static GeocodeQuery Create(
        string? street,
        string? postalCode,
        string? city,
        CountryCode? country)
    {
        if (string.IsNullOrWhiteSpace(street)
            && string.IsNullOrWhiteSpace(postalCode)
            && string.IsNullOrWhiteSpace(city))
        {
            throw new ArgumentException(
                "A geocode query needs a street, a postal code or a city — a country alone "
                + "narrows a search rather than naming a place.");
        }

        return new GeocodeQuery(
            Trimmed(street),
            Trimmed(postalCode),
            Trimmed(city),
            country);
    }

    private static string? Trimmed(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
