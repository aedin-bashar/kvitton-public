using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Kvitton.Application.Geocoding;
using Kvitton.Domain.Merchants;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Geocoding.Nominatim;

public sealed class NominatimGeocoder : IGeocoder
{
    private readonly HttpClient _httpClient;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _minimumInterval;
    private readonly ILogger<NominatimGeocoder> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset? _lastRequestAtUtc;

    public NominatimGeocoder(
        HttpClient httpClient,
        IOptions<GeocodingOptions> options,
        TimeProvider timeProvider,
        ILogger<NominatimGeocoder> logger)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _httpClient = httpClient;
        _timeProvider = timeProvider;
        _logger = logger;
        _minimumInterval = TimeSpan.FromSeconds(1.0 / options.Value.RequestsPerSecond);
    }

    public async Task<GeocodeResult> GeocodeAsync(
        GeocodeQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.ShopText is not null)
        {
            return await SearchShopAsync(query, query.ShopText, cancellationToken).ConfigureAwait(false);
        }

        if (query.ShopName is not null)
        {
            return await SearchAsync(query, named: true, freeText: true, cancellationToken).ConfigureAwait(false);
        }

        var named = Merchant.IsNamedLocation(query.Street, query.PostalCode, query.City);
        var result = await SearchAsync(query, named, freeText: named, cancellationToken).ConfigureAwait(false);
        return named && result.Outcome == GeocodeOutcome.NotFound
            ? await SearchAsync(query, named, freeText: false, cancellationToken).ConfigureAwait(false)
            : result;
    }

    private async Task<GeocodeResult> SearchShopAsync(
        GeocodeQuery query, string shopText, CancellationToken cancellationToken)
    {
        foreach (var text in ShopMatch.Searches(shopText, query.City))
        {
            var uri = new Uri(
                $"search?format=jsonv2&limit=40&addressdetails=1&layer=poi&countrycodes=se&q={Uri.EscapeDataString(text)}",
                UriKind.Relative);
            var (results, failure) = await FetchAsync(uri, cancellationToken).ConfigureAwait(false);
            if (failure is not null)
            {
                return failure;
            }

            NominatimSearchResult[] shops = [.. results.Where(item => item.Category == "shop" && item.Address is not null)];
            var (index, uncertain) = ShopMatch.Find(
                shopText,
                query.PostalCode,
                query.City,
                [.. shops.Select(shop => new ShopCandidate(
                    shop.Name, shop.Address!.Road, shop.Address.PostalCode, TownOf(shop.Address)))]);

            if (index is { } match)
            {
                var shop = shops[match];
                var postalCode = shop.Address!.PostalCode;

                return TryReadPoint(shop, out var latitude, out var longitude)
                    ? GeocodeResult.ShopFound(
                        latitude,
                        longitude,
                        StreetOf(shop.Address),
                        postalCode?.Length <= Merchant.PostalCodeMaxLength ? postalCode : null,
                        TownOf(shop.Address)!)
                    : GeocodeResult.Failed("Nominatim returned coordinates that could not be parsed.");
            }

            if (uncertain)
            {
                break;
            }
        }

        return GeocodeResult.NotFound();
    }

    private async Task<(IReadOnlyList<NominatimSearchResult> Results, GeocodeResult? Failure)> FetchAsync(
        Uri uri, CancellationToken cancellationToken)
    {
        await ThrottleAsync(cancellationToken).ConfigureAwait(false);

        HttpResponseMessage response;

        try
        {
            response = await _httpClient
                .GetAsync(uri, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Could not reach Nominatim to geocode an address.");

            return ([], GeocodeResult.Failed(exception.Message));
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("The request to Nominatim timed out.");

            return ([], GeocodeResult.Failed("The request to Nominatim timed out."));
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Nominatim answered {StatusCode} for a geocoding request.",
                    (int)response.StatusCode);

                return ([], GeocodeResult.Failed($"Nominatim answered HTTP {(int)response.StatusCode}."));
            }

            try
            {
                var results = await response.Content
                    .ReadFromJsonAsync<IReadOnlyList<NominatimSearchResult>>(cancellationToken)
                    .ConfigureAwait(false);

                return (results ?? [], null);
            }
            catch (JsonException exception)
            {
                _logger.LogWarning(exception, "Nominatim's response could not be parsed.");

                return ([], GeocodeResult.Failed("Nominatim's response could not be parsed."));
            }
        }
    }

    private async Task<GeocodeResult> SearchAsync(
        GeocodeQuery query, bool named, bool freeText, CancellationToken cancellationToken)
    {
        var (results, failure) = await FetchAsync(BuildRequestUri(query, named, freeText), cancellationToken)
            .ConfigureAwait(false);
        if (failure is not null)
        {
            return failure;
        }

        var matches = named
            ? results.Where(item => MatchesLocation(item, query)).Take(2).ToArray()
            : [.. results.Take(1)];
        if (matches.Length == 0 || (query.ShopName is not null && matches.Length != 1))
        {
            return GeocodeResult.NotFound();
        }

        return TryReadPoint(matches[0], out var latitude, out var longitude)
            ? GeocodeResult.Success(
                latitude, longitude, query.ShopName is null ? null : StreetOf(matches[0].Address))
            : GeocodeResult.Failed("Nominatim returned coordinates that could not be parsed.");
    }

    private bool TryReadPoint(NominatimSearchResult match, out decimal latitude, out decimal longitude)
    {
        longitude = default;
        if (TryParseCoordinate(match.Latitude, out latitude)
            && TryParseCoordinate(match.Longitude, out longitude)
            && latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180)
        {
            return true;
        }

        _logger.LogWarning(
            "Nominatim returned coordinates that could not be parsed: {Latitude}, {Longitude}.",
            match.Latitude,
            match.Longitude);

        return false;
    }

    private static string? StreetOf(NominatimAddress? address)
    {
        if (address is not { Road: { Length: > 0 } road })
        {
            return null;
        }

        var line = $"{road} {address.HouseNumber}".Trim();
        return line.Length <= Merchant.AddressMaxLength ? line : null;
    }

    private static string? TownOf(NominatimAddress address) => address.City ?? address.Town ?? address.Village;

    private async Task ThrottleAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (_lastRequestAtUtc is { } last)
            {
                var remaining = _minimumInterval - (_timeProvider.GetUtcNow() - last);

                if (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining, cancellationToken).ConfigureAwait(false);
                }
            }

            _lastRequestAtUtc = _timeProvider.GetUtcNow();
        }
        finally
        {
            _gate.Release();
        }
    }

    private static bool MatchesLocation(NominatimSearchResult item, GeocodeQuery query)
    {
        static bool Same(string? left, string? right) =>
            string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);

        return item.Address is { } address
            && Same(TownOf(address), query.City)
            && Same(address.PostalCode?.Replace(" ", string.Empty, StringComparison.Ordinal),
                query.PostalCode?.Replace(" ", string.Empty, StringComparison.Ordinal))
            && (query.Country is null || Same(address.CountryCode, query.Country.Value))
            && (query.ShopName is { } shop
                ? item.Category == "shop" && Same(item.Name, shop)
                : Same(item.Name ?? address.Road, query.Street));
    }

    private static Uri BuildRequestUri(GeocodeQuery query, bool named, bool freeText)
    {
        var parameters = new List<string>
        {
            "format=jsonv2", named ? "limit=5" : "limit=1", named ? "addressdetails=1" : "addressdetails=0",
        };

        if (freeText)
        {
            AddIfPresent(parameters, "q", $"{query.ShopName ?? query.Street}, {query.PostalCode} {query.City}");
        }
        else
        {
            AddIfPresent(parameters, "street", query.Street);
            AddIfPresent(parameters, "postalcode", query.PostalCode);
            AddIfPresent(parameters, "city", query.City);
        }

        AddIfPresent(parameters, "countrycodes", query.Country?.Value.ToLowerInvariant());

        return new Uri("search?" + string.Join('&', parameters), UriKind.Relative);
    }

    private static void AddIfPresent(List<string> parameters, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parameters.Add($"{key}={Uri.EscapeDataString(value)}");
        }
    }

    private static bool TryParseCoordinate(string? value, out decimal coordinate)
    {
        if (value is null)
        {
            coordinate = default;
            return false;
        }

        return decimal.TryParse(
            value,
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out coordinate);
    }
}
