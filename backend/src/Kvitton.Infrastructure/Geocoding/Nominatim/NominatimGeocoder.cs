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

    private async Task<GeocodeResult> SearchAsync(
        GeocodeQuery query, bool named, bool freeText, CancellationToken cancellationToken)
    {
        await ThrottleAsync(cancellationToken).ConfigureAwait(false);

        HttpResponseMessage response;

        try
        {
            response = await _httpClient
                .GetAsync(BuildRequestUri(query, named, freeText), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Could not reach Nominatim to geocode an address.");

            return GeocodeResult.Failed(exception.Message);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("The request to Nominatim timed out.");

            return GeocodeResult.Failed("The request to Nominatim timed out.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Nominatim answered {StatusCode} for a geocoding request.",
                    (int)response.StatusCode);

                return GeocodeResult.Failed($"Nominatim answered HTTP {(int)response.StatusCode}.");
            }

            IReadOnlyList<NominatimSearchResult>? results;

            try
            {
                results = await response.Content
                    .ReadFromJsonAsync<IReadOnlyList<NominatimSearchResult>>(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (JsonException exception)
            {
                _logger.LogWarning(exception, "Nominatim's response could not be parsed.");

                return GeocodeResult.Failed("Nominatim's response could not be parsed.");
            }

            if (results is not { Count: > 0 })
            {
                return GeocodeResult.NotFound();
            }

            var matches = named ? results.Where(item => MatchesLocation(item, query)).Take(2).ToArray() : [results[0]];
            if (query.ShopName is not null && matches.Length != 1)
            {
                return GeocodeResult.NotFound();
            }

            var match = matches.FirstOrDefault();
            if (match is null)
            {
                return GeocodeResult.NotFound();
            }

            if (!TryParseCoordinate(match.Latitude, out var latitude)
                || !TryParseCoordinate(match.Longitude, out var longitude)
                || latitude is < -90 or > 90 || longitude is < -180 or > 180)
            {
                _logger.LogWarning(
                    "Nominatim returned coordinates that could not be parsed: {Latitude}, {Longitude}.",
                    match.Latitude,
                    match.Longitude);

                return GeocodeResult.Failed("Nominatim returned coordinates that could not be parsed.");
            }

            string? street = null;
            if (query.ShopName is not null && match.Address is { Road: { Length: > 0 } road } address)
            {
                var line = $"{road} {address.HouseNumber}".Trim();
                if (line.Length <= Merchant.AddressMaxLength)
                {
                    street = line;
                }
            }

            return GeocodeResult.Success(latitude, longitude, street);
        }
    }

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
            && Same(address.City ?? address.Town ?? address.Village, query.City)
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
