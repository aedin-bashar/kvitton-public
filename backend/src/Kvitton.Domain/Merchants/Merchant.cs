using System.Text.RegularExpressions;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Common;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Merchants;

public sealed partial class Merchant : AggregateRoot<MerchantId>
{
    public const int AddressMaxLength = 400;

    public const int PostalCodeMaxLength = 20;

    public const int CityMaxLength = 120;

    private Merchant()
    {
    }

    private Merchant(MerchantId id, MerchantName name, DateTimeOffset createdAtUtc)
        : base(id)
    {
        CanonicalName = name.Value;
        NormalisedKey = name.NormalisedKey;
        GeocodeStatus = MerchantGeocodeStatus.NotAttempted;
        CreatedAtUtc = createdAtUtc;
    }

    public string CanonicalName { get; private set; } = string.Empty;

    public string NormalisedKey { get; private set; } = string.Empty;

    public string? Address { get; private set; }

    public string? PostalCode { get; private set; }

    public string? City { get; private set; }

    public CountryCode? Country { get; private set; }

    public MerchantGeocodeStatus GeocodeStatus { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public CategoryId? DefaultCategoryId { get; private set; }

    public decimal? Latitude { get; private set; }

    public decimal? Longitude { get; private set; }

    public DateTimeOffset? GeocodedAtUtc { get; private set; }

    private bool GeocodeIsSettled =>
        GeocodeStatus is MerchantGeocodeStatus.Success or MerchantGeocodeStatus.NotFound;

    public bool HasWholeAddress =>
        Address is not null && PostalCode is not null && City is not null && Country is not null;

    public static Merchant FirstSeen(MerchantName name, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(name);

        return new Merchant(MerchantId.New(), name, nowUtc.ToUniversalTime());
    }

    [GeneratedRegex(@"^(?:SE-)?(?<postal>[0-9]{3} ?[0-9]{2})\s+(?<city>\p{L}[\p{L} .'-]*)$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex PostalLocality();

    public static bool IsPostalLocality(string? text) => text is not null && PostalLocality().IsMatch(text);

    private Match PostalAddress() => (Address, PostalCode, City) switch
    {
        ({ } value, null, null) => PostalLocality().Match(value),
        (null, { } code, { } city) => PostalLocality().Match($"{code} {city}"),
        _ => Match.Empty,
    };

    public bool HasPostalOnlyAddress() => PostalAddress().Success;

    [GeneratedRegex(@"(?:\s+AB)?\s*\([0-9]{1,6}\)$|\s+AB$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex BranchSuffix();

    // Only a plain shop name may be sent to the geocoder.
    private string? SearchableName()
    {
        if (Country is { Value: not "SE" } || Latitude is not null || Longitude is not null)
        {
            return null;
        }

        var name = BranchSuffix().Replace(CanonicalName, "").Trim();
        return name.Count(char.IsLetter) < 3 || !name.All(c => char.IsLetter(c) || " &'.:-".Contains(c))
            ? null
            : name;
    }

    public (string Name, string Postal, string Town)? PostalShop()
    {
        var match = PostalAddress();
        if (SearchableName() is not { } name || !match.Success || match.Groups["city"].Length > CityMaxLength)
        {
            return null;
        }

        return (name, match.Groups["postal"].Value, match.Groups["city"].Value);
    }

    /// <summary>What to search for when the address does not lead to the shop.</summary>
    public (string Name, string? Postal, string? Town)? ShopSearch()
    {
        if (SearchableName() is not { } name)
        {
            return null;
        }

        var match = PostalAddress();
        var town = City ?? (match.Success ? match.Groups["city"].Value : null);

        // Without a known town the name must hold both the shop and its town.
        return town is null && ShopWords.Of(name).Count < 2
            ? null
            : (name, PostalCode ?? (match.Success ? match.Groups["postal"].Value : null), town);
    }

    public bool AddressOnlyRepeatsName() =>
        Address is not null && PostalCode is null && City is null
        && ShopWords.Of(Address).All(ShopWords.Of(CanonicalName).Contains);

    public bool CanRetryShopSearch() =>
        GeocodeStatus == MerchantGeocodeStatus.NotFound && GeocodedAtUtc is null && ShopSearch() is not null;

    public bool CanRetryPostalShop() =>
        GeocodeStatus == MerchantGeocodeStatus.NotFound && GeocodedAtUtc is null && PostalShop() is not null;

    private bool TryUpgradeAddress(string? address, CountryCode? country)
    {
        if (string.IsNullOrWhiteSpace(address) || address.Length > AddressMaxLength
            || (country is not null && Country is not null && country != Country))
        {
            return false;
        }

        var knownRoad = GeocodeStatus == MerchantGeocodeStatus.Success && IsNamedLocation(Address, PostalCode, City);
        var current = knownRoad ? PostalLocality().Match($"{PostalCode} {City}") : PostalAddress();
        if (!current.Success)
        {
            return false;
        }

        var full = SingleLineAddress().Match(address.Trim());
        if (!full.Success || full.Groups["city"].Length > CityMaxLength
            || !string.Equals(current.Groups["city"].Value, full.Groups["city"].Value, StringComparison.OrdinalIgnoreCase)
            || current.Groups["postal"].Value.Replace(" ", "", StringComparison.Ordinal)
                != full.Groups["postal"].Value.Replace(" ", "", StringComparison.Ordinal))
        {
            return false;
        }

        var street = full.Groups["street"].Value;
        if (knownRoad)
        {
            var split = street.LastIndexOf(' ');
            if (split <= 0 || split == street.Length - 1 || !char.IsDigit(street[split + 1])
                || !string.Equals(street[..split].Replace(" ", "", StringComparison.Ordinal),
                    Address!.Replace(" ", "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            Address = street;
            return true;
        }

        if (GeocodeStatus == MerchantGeocodeStatus.Success)
        {
            Address = street;
            PostalCode = full.Groups["postal"].Value;
            City = full.Groups["city"].Value;
            Country ??= country;
            return true;
        }

        CorrectAddress(street, full.Groups["postal"].Value, full.Groups["city"].Value, country ?? Country);
        return true;
    }

    public void DescribeAddress(
        string? address,
        string? postalCode,
        string? city,
        CountryCode? country)
    {
        if (TryUpgradeAddress(address, country) || GeocodeIsSettled)
        {
            return;
        }

        Address ??= Part(address, AddressMaxLength);
        PostalCode ??= Part(postalCode, PostalCodeMaxLength);
        City ??= Part(city, CityMaxLength);
        Country ??= country;
    }

    // DocumentAI can supply the entire address in the street field. Never split
    // an already structured address or invalidate a successful cached location.
    [GeneratedRegex(@"^(?<street>[^,\r\n]*\p{L}[^,\r\n]*?)\s*(?:,|\s)\s*(?:SE-)?(?<postal>[0-9]{3} ?[0-9]{2})\s+(?<city>\p{L}[\p{L} .'-]*)$", RegexOptions.NonBacktracking)]
    private static partial Regex SingleLineAddress();

    private Match? AddressParts()
    {
        if (GeocodeStatus == MerchantGeocodeStatus.Success || Address is null
            || PostalCode is not null || City is not null || Latitude is not null || Longitude is not null)
        {
            return null;
        }

        var parts = SingleLineAddress().Match(Address);
        return parts.Success && parts.Groups["city"].Length <= CityMaxLength ? parts : null;
    }

    public bool CanStructureAddress() => AddressParts() is not null;

    public static bool IsNamedLocation(string? street, string? postalCode, string? city) =>
        street is { Length: > 0 } && street.Any(char.IsLetter)
        && !char.IsDigit(street[^1])
        && !(street.Length > 1 && char.IsLetter(street[^1]) && char.IsDigit(street[^2]))
        && !string.IsNullOrWhiteSpace(postalCode) && !string.IsNullOrWhiteSpace(city);

    public bool CanRetryNamedLocation() =>
        GeocodeStatus == MerchantGeocodeStatus.NotFound && GeocodedAtUtc is null
        && Latitude is null && Longitude is null && IsNamedLocation(Address, PostalCode, City);

    public void StructureAddressForGeocoding()
    {
        if (CanRetryNamedLocation() || CanRetryPostalShop() || CanRetryShopSearch())
        {
            GeocodeStatus = MerchantGeocodeStatus.NotAttempted;
        }
        else if (AddressParts() is { } parts)
        {
            CorrectAddress(parts.Groups["street"].Value, parts.Groups["postal"].Value, parts.Groups["city"].Value, Country);
        }
    }

    public void RecordGeocodeSuccess(decimal latitude, decimal longitude, DateTimeOffset geocodedAtUtc)
    {
        if (GeocodeIsSettled)
        {
            return;
        }

        Latitude = latitude;
        Longitude = longitude;
        GeocodedAtUtc = geocodedAtUtc.ToUniversalTime();
        GeocodeStatus = MerchantGeocodeStatus.Success;
    }

    public void RecordGeocodeNotFound(DateTimeOffset? attemptedAtUtc = null)
    {
        if (GeocodeIsSettled)
        {
            return;
        }

        GeocodeStatus = MerchantGeocodeStatus.NotFound;
        GeocodedAtUtc = attemptedAtUtc?.ToUniversalTime();
    }

    public void RecordGeocodeFailure()
    {
        if (GeocodeIsSettled)
        {
            return;
        }

        GeocodeStatus = MerchantGeocodeStatus.Failed;
    }

    public void SetDefaultCategory(CategoryId categoryId)
    {
        if (categoryId != Category.FallbackId && (DefaultCategoryId is null || DefaultCategoryId == Category.FallbackId))
        {
            DefaultCategoryId = categoryId;
        }
    }

    public void CorrectAddress(
        string? address,
        string? postalCode,
        string? city,
        CountryCode? country)
    {
        var street = Typed(address, AddressMaxLength, nameof(address));
        var postal = Typed(postalCode, PostalCodeMaxLength, nameof(postalCode));
        var town = Typed(city, CityMaxLength, nameof(city));

        if (street is null && postal is null && town is null)
        {
            throw new ArgumentException(
                "An address correction must set a street, a postal code or a city — a country on its "
                    + "own is not a place a geocoder can find.",
                nameof(address));
        }

        Address = street;
        PostalCode = postal;
        City = town;
        Country = country;

        Latitude = null;
        Longitude = null;
        GeocodedAtUtc = null;
        GeocodeStatus = MerchantGeocodeStatus.NotAttempted;
    }

    private static string? Part(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();

        return trimmed.Length > maxLength ? null : trimmed;
    }

    private static string? Typed(string? value, int maxLength, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();

        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException(
                $"cannot be longer than {maxLength} characters.",
                paramName);
        }

        return trimmed;
    }
}
