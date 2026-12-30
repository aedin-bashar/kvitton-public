using System.Diagnostics;
using System.Net;
using System.Text;
using Kvitton.Application.Geocoding;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Geocoding;
using Kvitton.Infrastructure.Geocoding.Nominatim;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Geocoding;

public class NominatimGeocoderTests
{
    private const string Shop = """
        {"category":"shop","name":"Dressmann","lat":"55.6050558","lon":"13.0032146",
         "address":{"road":"Stora Exempels väg","city":"Malmö","postcode":"214 32","country_code":"se"}}
        """;

    private static GeocodeQuery PostalShop()
    {
        var shop = Merchant.FirstSeen(MerchantName.From("Dressmann AB(329)"), DateTimeOffset.UnixEpoch);
        shop.DescribeAddress("214 32 MALMÖ", null, null, null);
        return GeocodeQuery.ForMerchant(shop);
    }

    [Fact]
    public async Task Postal_shop_search_selects_the_only_matching_branch()
    {
        var other = Shop.Replace("214 32", "211 46", StringComparison.Ordinal)
            .Replace("55.6050558", "55.5956491", StringComparison.Ordinal);
        var handler = new StubHandler(_ => JsonResponse($"[{other},{Shop}]"));
        var result = await Geocoder(handler).GeocodeAsync(PostalShop());
        var uri = Assert.Single(handler.Requests).RequestUri!;
        Assert.Contains("q=Dressmann, 214 32 MALMÖ", Uri.UnescapeDataString(uri.Query), StringComparison.Ordinal);
        Assert.Contains("countrycodes=se", uri.Query, StringComparison.Ordinal);
        Assert.Equal(55.6050558m, result.Latitude);
        Assert.Equal("Stora Exempels väg", result.ShopStreet);
    }

    [Theory]
    [InlineData("Malmö", "Lund")]
    [InlineData("214 32", "211 46")]
    [InlineData("Dressmann", "Dressmann XL")]
    [InlineData("shop", "place")]
    [InlineData("se", "no")]
    public async Task Postal_shop_requires_a_verified_shop(string original, string replacement)
    {
        var handler = new StubHandler(_ => JsonResponse($"[{Shop.Replace(original, replacement, StringComparison.Ordinal)}]"));
        Assert.Equal(GeocodeOutcome.NotFound, (await Geocoder(handler).GeocodeAsync(PostalShop())).Outcome);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Two_matching_shops_are_ambiguous_even_if_one_ranks_first()
    {
        var handler = new StubHandler(_ => JsonResponse($"[{Shop},{Shop}]"));
        Assert.Equal(GeocodeOutcome.NotFound, (await Geocoder(handler).GeocodeAsync(PostalShop())).Outcome);
        Assert.Single(handler.Requests);
    }

    private static GeocodeQuery NameOnlyShop()
    {
        var shop = Merchant.FirstSeen(MerchantName.From("ICA Maxi Malmö Angsvagen"), DateTimeOffset.UnixEpoch);
        shop.DescribeAddress("ICA Maxi Malmö Angsvagen", null, null, null);
        return GeocodeQuery.ForShopSearch(shop)!;
    }

    [Fact]
    public async Task A_shop_is_found_by_name_and_town_when_the_receipt_has_no_address()
    {
        // Made-up answers in OpenStreetMap's format.
        const string charger = """
            [{"category":"amenity","name":"ICA Maxi Stormarknad Malmö","lat":"55.6014700","lon":"13.0152560",
              "address":{"road":"Ängsvägen","city":"Malmö","postcode":"211 00","country_code":"se"}}]
            """;
        const string shops = """
            [{"category":"shop","name":"Maxi ICA Stormarknad Toftanäs","lat":"55.5972526","lon":"13.0982698",
              "address":{"road":"Topplocksgatan","house_number":"10","city":"Malmö","postcode":"212 41","country_code":"se"}},
             {"category":"shop","name":"ICA Maxi Ängsvägen","lat":"55.6012326","lon":"13.0167578",
              "address":{"road":"Exempelgatan","house_number":"4","city":"Malmö","postcode":"211 00","country_code":"se"}}]
            """;
        var handler = new StubHandler(request => JsonResponse(
            Uri.UnescapeDataString(request.RequestUri!.Query).Contains("Angsvagen", StringComparison.Ordinal)
                ? charger
                : shops));

        var result = await Geocoder(handler, 100).GeocodeAsync(NameOnlyShop());

        Assert.Equal(2, handler.Requests.Count);
        Assert.EndsWith("q=ICA Maxi Malmö", Uri.UnescapeDataString(handler.Requests[1].RequestUri!.Query), StringComparison.Ordinal);
        Assert.Equal(55.6012326m, result.Latitude);
        Assert.Equal("Exempelgatan 4", result.ShopStreet);
        Assert.Equal("211 00", result.ShopPostalCode);
        Assert.Equal("Malmö", result.ShopTown);
    }

    [Fact]
    public async Task A_shop_search_that_is_rate_limited_stops_and_can_be_retried()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        Assert.Equal(GeocodeOutcome.Failed, (await Geocoder(handler).GeocodeAsync(NameOnlyShop())).Outcome);
        Assert.Single(handler.Requests);
    }

    private const string Mall = """
        [{"name":"Jägersro Center","lat":"55.5698743","lon":"13.0585169",
          "address":{"road":"Jägersrovägen","city":"Malmö","postcode":"213 75","country_code":"se"}}]
        """;

    private static GeocodeQuery Outlet() => GeocodeQuery.Create("JÄGERSRO CENTER", "21375", "Malmö", null);

    [Fact]
    public async Task A_named_centre_is_found_by_free_text_without_a_house_number()
    {
        var handler = new StubHandler(_ => JsonResponse(Mall));
        var result = await Geocoder(handler).GeocodeAsync(Outlet());
        var uri = Assert.Single(handler.Requests).RequestUri!;
        Assert.Contains("q=JÄGERSRO CENTER, 21375 Malmö", Uri.UnescapeDataString(uri.Query), StringComparison.Ordinal);
        Assert.Contains("addressdetails=1", uri.Query, StringComparison.Ordinal);
        Assert.DoesNotContain("street=", uri.Query, StringComparison.Ordinal);
        Assert.Equal(55.5698743m, result.Latitude);
        Assert.Equal(13.0585169m, result.Longitude);
    }

    [Theory]
    [InlineData("Malmö", "Lund")]
    [InlineData("213 75", "213 76")]
    [InlineData("Jägersro Center", "Other centre")]
    public async Task A_different_place_is_not_accepted(string original, string replacement)
    {
        var handler = new StubHandler(_ => JsonResponse(Mall.Replace(original, replacement, StringComparison.Ordinal)));
        var result = await Geocoder(handler, 100).GeocodeAsync(Outlet());
        Assert.Equal(GeocodeOutcome.NotFound, result.Outcome);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task A_street_without_a_number_can_match_the_structured_fallback()
    {
        const string road = """
            [{"name":"Jägersrovägen","lat":"55.57","lon":"13.06",
              "address":{"road":"Jägersrovägen","city":"Malmö","postcode":"213 75","country_code":"se"}}]
            """;
        var handler = new StubHandler(request => JsonResponse(
            request.RequestUri!.Query.Contains("street=", StringComparison.Ordinal) ? road : "[]"));
        var result = await Geocoder(handler, 100).GeocodeAsync(
            GeocodeQuery.Create("Jägersrovägen", "21375", "Malmö", CountryCode.From("SE")));
        Assert.True(result.IsSuccess);
        Assert.Equal(2, handler.Requests.Count);
        Assert.DoesNotContain("q=", handler.Requests[1].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rate_limiting_does_not_trigger_a_second_request()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var result = await Geocoder(handler).GeocodeAsync(Outlet());
        Assert.Equal(GeocodeOutcome.Failed, result.Outcome);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task A_match_is_read_as_success()
    {
        var handler = new StubHandler(_ => JsonResponse(
            """[{"lat":"59.334591","lon":"18.063240"}]"""));

        var result = await Geocoder(handler).GeocodeAsync(FullAddress());

        Assert.True(result.IsSuccess);
        Assert.Equal(59.334591m, result.Latitude);
        Assert.Equal(18.063240m, result.Longitude);
    }

    [Fact]
    public async Task An_empty_answer_is_not_found()
    {
        var handler = new StubHandler(_ => JsonResponse("[]"));

        var result = await Geocoder(handler).GeocodeAsync(FullAddress());

        Assert.Equal(GeocodeOutcome.NotFound, result.Outcome);
        Assert.False(result.IsSuccess);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task A_non_success_status_is_a_failure_worth_asking_again(HttpStatusCode status)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(status));

        var result = await Geocoder(handler).GeocodeAsync(FullAddress());

        Assert.Equal(GeocodeOutcome.Failed, result.Outcome);
        Assert.NotNull(result.ErrorDetail);
    }

    [Fact]
    public async Task A_response_that_is_not_json_is_a_failure_not_an_exception()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html>not json</html>", Encoding.UTF8, "text/html"),
        });

        var result = await Geocoder(handler).GeocodeAsync(FullAddress());

        Assert.Equal(GeocodeOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Coordinates_that_do_not_parse_are_a_failure_not_an_exception()
    {
        var handler = new StubHandler(_ => JsonResponse(
            """[{"lat":"not-a-number","lon":"18.063240"}]"""));

        var result = await Geocoder(handler).GeocodeAsync(FullAddress());

        Assert.Equal(GeocodeOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task A_broken_connection_is_a_failure_not_an_exception()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("connection refused"));

        var result = await Geocoder(handler).GeocodeAsync(FullAddress());

        Assert.Equal(GeocodeOutcome.Failed, result.Outcome);
        Assert.Contains("connection refused", result.ErrorDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancellation_by_the_caller_still_throws_rather_than_answering_failed()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var handler = new StubHandler(_ => JsonResponse("[]"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Geocoder(handler).GeocodeAsync(FullAddress(), cts.Token));
    }

    [Fact]
    public async Task A_null_query_is_refused()
    {
        var handler = new StubHandler(_ => JsonResponse("[]"));

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Geocoder(handler).GeocodeAsync(null!));
    }

    [Fact]
    public async Task The_request_carries_the_address_as_structured_parameters()
    {
        var handler = new StubHandler(_ => JsonResponse("[]"));

        await Geocoder(handler).GeocodeAsync(
            GeocodeQuery.Create("Kungsgatan 1", "111 43", "Stockholm", CountryCode.From("SE")));

        var uri = Assert.Single(handler.Requests).RequestUri!;

        Assert.Contains("street=Kungsgatan%201", uri.Query, StringComparison.Ordinal);
        Assert.Contains("postalcode=111%2043", uri.Query, StringComparison.Ordinal);
        Assert.Contains("city=Stockholm", uri.Query, StringComparison.Ordinal);
        Assert.Contains("countrycodes=se", uri.Query, StringComparison.Ordinal);
        Assert.DoesNotContain("country=", uri.Query, StringComparison.Ordinal);
        Assert.Contains("format=jsonv2", uri.Query, StringComparison.Ordinal);
        Assert.Contains("limit=1", uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_city_only_query_omits_the_parts_it_does_not_have()
    {
        var handler = new StubHandler(_ => JsonResponse("[]"));

        await Geocoder(handler).GeocodeAsync(
            GeocodeQuery.Create(street: null, postalCode: null, "Stockholm", country: null));

        var uri = Assert.Single(handler.Requests).RequestUri!;

        Assert.DoesNotContain("street=", uri.Query, StringComparison.Ordinal);
        Assert.DoesNotContain("postalcode=", uri.Query, StringComparison.Ordinal);
        Assert.Contains("city=Stockholm", uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sequential_calls_are_spaced_by_the_configured_interval()
    {
        var handler = new StubHandler(_ => JsonResponse("[]"));
        var geocoder = Geocoder(handler, requestsPerSecond: 20);

        var stopwatch = Stopwatch.StartNew();

        await geocoder.GeocodeAsync(FullAddress());
        await geocoder.GeocodeAsync(FullAddress());

        stopwatch.Stop();

        Assert.True(
            stopwatch.ElapsedMilliseconds >= 45,
            $"Expected at least ~50 ms between two calls at 20 req/s; measured {stopwatch.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public async Task Concurrent_calls_are_serialised_rather_than_run_in_parallel()
    {
        var handler = new StubHandler(_ => JsonResponse("[]"));
        var geocoder = Geocoder(handler, requestsPerSecond: 20);

        var stopwatch = Stopwatch.StartNew();

        await Task.WhenAll(
            geocoder.GeocodeAsync(FullAddress()),
            geocoder.GeocodeAsync(FullAddress()),
            geocoder.GeocodeAsync(FullAddress()));

        stopwatch.Stop();

        Assert.True(
            stopwatch.ElapsedMilliseconds >= 95,
            $"Expected three calls at 20 req/s to take at least ~100 ms serialised; measured {stopwatch.ElapsedMilliseconds} ms.");
    }

    private static GeocodeQuery FullAddress() =>
        GeocodeQuery.Create("Kungsgatan 1", "111 43", "Stockholm", CountryCode.From("SE"));

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private static NominatimGeocoder Geocoder(HttpMessageHandler handler, double requestsPerSecond = 1.0)
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://nominatim.example.invalid/"),
        };

        return new NominatimGeocoder(
            httpClient,
            Options.Create(new GeocodingOptions { RequestsPerSecond = requestsPerSecond }),
            TimeProvider.System,
            NullLogger<NominatimGeocoder>.Instance);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);

            return Task.FromResult(_respond(request));
        }
    }
}
