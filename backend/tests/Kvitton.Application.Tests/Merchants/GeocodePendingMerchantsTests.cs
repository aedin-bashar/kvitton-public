using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Geocoding;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Merchants;

public class GeocodePendingMerchantsTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 26, 9, 0, 0, TimeSpan.Zero);

    private static readonly GeocodeResult Placed = GeocodeResult.Success(55.6050m, 13.0038m);

    [Fact]
    public async Task A_shop_the_geocoder_places_is_recorded_as_success()
    {
        var world = new World();

        var merchant = world.Pending("ICA Maxi", Now.AddDays(-1));

        world.Geocoder = StubGeocoder.Always(Placed);

        var result = await world.GeocodeAsync();

        Assert.Equal(new GeocodedMerchants(Succeeded: 1, NotFound: 0, Failed: 0), result.Value);
        Assert.Equal(MerchantGeocodeStatus.Success, merchant.GeocodeStatus);
        Assert.Equal(55.6050m, merchant.Latitude);
        Assert.Equal(13.0038m, merchant.Longitude);
        Assert.Equal(Now, merchant.GeocodedAtUtc);
    }

    [Fact]
    public async Task A_shop_the_geocoder_cannot_place_is_recorded_as_not_found()
    {
        var world = new World();

        var merchant = world.Pending("No Such Shop", Now.AddDays(-1));

        world.Geocoder = StubGeocoder.Always(GeocodeResult.NotFound());

        var result = await world.GeocodeAsync();

        Assert.Equal(new GeocodedMerchants(Succeeded: 0, NotFound: 1, Failed: 0), result.Value);
        Assert.Equal(MerchantGeocodeStatus.NotFound, merchant.GeocodeStatus);
        Assert.Null(merchant.Latitude);
    }

    [Fact]
    public async Task A_shop_the_geocoder_could_not_reach_is_recorded_as_failed_and_stays_retryable()
    {
        var world = new World();

        var merchant = world.Pending("Willys", Now.AddDays(-1));

        world.Geocoder = StubGeocoder.Always(GeocodeResult.Failed("could not reach Nominatim"));

        var result = await world.GeocodeAsync();

        Assert.Equal(new GeocodedMerchants(Succeeded: 0, NotFound: 0, Failed: 1), result.Value);
        Assert.Equal(MerchantGeocodeStatus.Failed, merchant.GeocodeStatus);

        var stillPending = await world.Merchants.FindPendingGeocodingAsync(20);

        Assert.Same(merchant, Assert.Single(stillPending));
    }

    [Fact]
    public async Task A_previously_failed_shop_is_retried_alongside_a_never_attempted_one()
    {
        var world = new World();

        var failedBefore = world.Pending("Coop", Now.AddDays(-2), alreadyFailed: true);
        var fresh = world.Pending("Circle K", Now.AddDays(-1));

        world.Geocoder = StubGeocoder.Answering(Placed, Placed);

        var result = await world.GeocodeAsync();

        Assert.Equal(2, result.Value.Succeeded);
        Assert.Equal(MerchantGeocodeStatus.Success, failedBefore.GeocodeStatus);
        Assert.Equal(MerchantGeocodeStatus.Success, fresh.GeocodeStatus);
    }

    [Theory]
    [InlineData(MerchantGeocodeStatus.Success)]
    [InlineData(MerchantGeocodeStatus.NotFound)]
    public async Task A_settled_shop_is_not_geocoded_again(MerchantGeocodeStatus settled)
    {
        var world = new World();

        var merchant = world.Pending("Already Placed", Now.AddDays(-1));

        if (settled is MerchantGeocodeStatus.Success)
        {
            merchant.RecordGeocodeSuccess(1m, 1m, Now);
        }
        else
        {
            merchant.RecordGeocodeNotFound();
        }

        var result = await world.GeocodeAsync();

        Assert.Equal(0, result.Value.Count);
        Assert.Empty(world.Geocoder.Requests);
    }

    [Fact]
    public async Task A_shop_with_no_address_at_all_is_left_alone()
    {
        var world = new World();

        var merchant = Merchant.FirstSeen(MerchantName.From("No Address Yet"), Now.AddDays(-1));

        world.Merchants.Added.Add(merchant);

        var result = await world.GeocodeAsync();

        Assert.Equal(0, result.Value.Count);
        Assert.Empty(world.Geocoder.Requests);
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, merchant.GeocodeStatus);
    }

    [Theory]
    [InlineData("Kulthusgatan 1, 21586 Malmö", "21586")]
    [InlineData("Kulthusgatan 1 215 86 Malmö", "215 86")]
    public async Task A_combined_address_is_split_before_the_first_lookup(string address, string postal)
    {
        var world = new World();
        var merchant = world.Pending("IKEA MALMÖ", Now, address, null, null);

        await world.GeocodeAsync();

        var query = Assert.Single(world.Geocoder.Requests);
        Assert.Equal("Kulthusgatan 1", query.Street);
        Assert.Equal(postal, query.PostalCode);
        Assert.Equal("Malmö", query.City);
        Assert.Equal(MerchantGeocodeStatus.Success, merchant.GeocodeStatus);
    }

    [Fact]
    public async Task A_shop_name_instead_of_an_address_is_searched_and_the_found_address_is_saved()
    {
        const string name = "ICA Maxi Malmö Angsvagen";
        var world = new World
        {
            Geocoder = StubGeocoder.Always(
                GeocodeResult.ShopFound(55.6012326m, 13.0167578m, "Exempelgatan 4", "211 00", "Malmö")),
        };
        var merchant = world.Pending(name, Now, name, null, null);

        await world.GeocodeAsync();

        Assert.Equal(name, Assert.Single(world.Geocoder.Requests).ShopText);
        Assert.Equal(MerchantGeocodeStatus.Success, merchant.GeocodeStatus);
        Assert.Equal(55.6012326m, merchant.Latitude);
        Assert.Equal("Exempelgatan 4", merchant.Address);
        Assert.Equal("211 00", merchant.PostalCode);
        Assert.Equal("Malmö", merchant.City);
    }

    [Fact]
    public async Task An_address_that_is_not_found_falls_back_to_the_shop_and_is_kept()
    {
        var world = new World
        {
            Geocoder = StubGeocoder.Answering(
                GeocodeResult.NotFound(),
                GeocodeResult.ShopFound(55m, 13m, "Kartgatan 2", "123 45", "Malmö")),
        };
        var merchant = world.Pending("Testshop", Now);

        await world.GeocodeAsync();

        Assert.Equal("Testshop", world.Geocoder.Requests[1].ShopText);
        Assert.Equal("123 45", world.Geocoder.Requests[1].PostalCode);
        Assert.Equal("Testgatan 1", merchant.Address);
        Assert.Equal(55m, merchant.Latitude);
    }

    [Fact]
    public async Task An_unreachable_shop_search_stays_retryable()
    {
        var world = new World
        {
            Geocoder = StubGeocoder.Answering(GeocodeResult.NotFound(), GeocodeResult.Failed("offline")),
        };
        var merchant = world.Pending("Testshop", Now);

        await world.GeocodeAsync();

        Assert.Equal(MerchantGeocodeStatus.Failed, merchant.GeocodeStatus);
    }

    [Fact]
    public async Task The_query_carries_the_address_the_merchant_has()
    {
        var world = new World();

        world.Pending(
            "ICA Maxi",
            Now.AddDays(-1),
            address: "Katrinelundsvägen 5",
            postalCode: "212 45",
            city: "Malmö",
            country: CountryCode.From("SE"));

        await world.GeocodeAsync();

        var query = Assert.Single(world.Geocoder.Requests);

        Assert.Equal("Katrinelundsvägen 5", query.Street);
        Assert.Equal("212 45", query.PostalCode);
        Assert.Equal("Malmö", query.City);
        Assert.Equal("SE", query.Country?.Value);
    }

    [Fact]
    public async Task A_pass_asks_the_repository_for_twenty_merchants_at_a_time()
    {
        var world = new World();

        await world.GeocodeAsync();

        Assert.Equal(20, Assert.Single(world.Merchants.PendingGeocodingReads));
    }

    [Fact]
    public async Task Three_pending_merchants_are_one_commit()
    {
        var world = new World();

        world.Pending("A", Now.AddDays(-3));
        world.Pending("B", Now.AddDays(-2));
        world.Pending("C", Now.AddDays(-1));

        world.Geocoder = StubGeocoder.Always(Placed);

        var result = await world.GeocodeAsync();

        Assert.Equal(3, result.Value.Succeeded);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_empty_pass_writes_nothing()
    {
        var world = new World();

        var result = await world.GeocodeAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.Count);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task The_cancellation_token_reaches_the_read_the_geocoder_and_the_save()
    {
        var world = new World();

        world.Pending("ICA Maxi", Now.AddDays(-1));

        using var cancellation = new CancellationTokenSource();

        await world.GeocodeAsync(cancellation.Token);

        Assert.Equal(cancellation.Token, world.Merchants.LastPendingGeocodingToken);
        Assert.Equal(cancellation.Token, world.Geocoder.LastToken);
        Assert.Equal(cancellation.Token, world.UnitOfWork.LastToken);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IMerchantRepository>(Merchants);
            services.AddSingleton<IGeocoder>(_ => Geocoder);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(Clock);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeMerchantRepository Merchants { get; } = new();

        public StubGeocoder Geocoder { get; set; } = StubGeocoder.Always(Placed);

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public FakeClock Clock { get; } = new(Now);

        public Merchant Pending(
            string name,
            DateTimeOffset createdAtUtc,
            string? address = "Testgatan 1",
            string? postalCode = "123 45",
            string? city = "Malmö",
            CountryCode? country = null,
            bool alreadyFailed = false)
        {
            var merchant = Merchant.FirstSeen(MerchantName.From(name), createdAtUtc);

            merchant.DescribeAddress(address, postalCode, city, country);

            if (alreadyFailed)
            {
                merchant.RecordGeocodeFailure();
            }

            Merchants.Added.Add(merchant);

            return merchant;
        }

        public async Task<Result<GeocodedMerchants>> GeocodeAsync(
            CancellationToken cancellationToken = default) =>
            await _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new GeocodePendingMerchants(), cancellationToken);
    }
}
