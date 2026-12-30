using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Insights;

public class GetTripsTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000f9");

    private static readonly HomeLocation Stockholm =
        new("Stockholm", "SE", 59.3293m, 18.0686m);

    [Fact]
    public async Task Three_consecutive_days_in_one_city_are_one_trip()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var shop = world.Shop("ICA Focus", "Göteborg", 57.7089m, 11.9746m);

        world.ReadModel.Rows =
        [
            Row(shop, 500.00m, new DateOnly(2026, 5, 12)),
            Row(shop, 340.00m, new DateOnly(2026, 5, 13)),
            Row(shop, 2400.00m, new DateOnly(2026, 5, 14)),
        ];

        var trip = Assert.Single((await world.GetAsync()).Value.Trips);

        Assert.Equal("Göteborg", trip.City);
        Assert.Equal("SE", trip.CountryCode);
        Assert.Equal(new DateOnly(2026, 5, 12), trip.StartDate);
        Assert.Equal(new DateOnly(2026, 5, 14), trip.EndDate);
        Assert.Equal(3, trip.ReceiptCount);
        Assert.Equal(3240.00m, trip.TotalSpent);
        Assert.Equal("SEK", trip.CurrencyCode);
        Assert.InRange(trip.DistanceFromHomeKm, 390.0, 410.0);
    }

    [Fact]
    public async Task A_shop_within_the_home_area_is_never_a_trip()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var local = world.Shop("ICA Maxi Lindhagen", "Stockholm", 59.3326m, 18.0075m);
        world.ReadModel.Rows = [Row(local, 200.00m, new DateOnly(2026, 5, 12))];

        Assert.Empty((await world.GetAsync()).Value.Trips);
    }

    [Fact]
    public async Task A_two_day_gap_stays_inside_one_trip()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var shop = world.Shop("ICA Focus", "Göteborg", 57.7089m, 11.9746m);

        world.ReadModel.Rows =
        [
            Row(shop, 100.00m, new DateOnly(2026, 5, 1)),
            Row(shop, 200.00m, new DateOnly(2026, 5, 3)),
        ];

        var trip = Assert.Single((await world.GetAsync()).Value.Trips);

        Assert.Equal(new DateOnly(2026, 5, 1), trip.StartDate);
        Assert.Equal(new DateOnly(2026, 5, 3), trip.EndDate);
        Assert.Equal(2, trip.ReceiptCount);
    }

    [Fact]
    public async Task A_wide_gap_in_the_same_city_is_two_trips()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var shop = world.Shop("ICA Focus", "Göteborg", 57.7089m, 11.9746m);

        world.ReadModel.Rows =
        [
            Row(shop, 100.00m, new DateOnly(2026, 5, 1)),
            Row(shop, 200.00m, new DateOnly(2026, 6, 1)),
        ];

        var trips = (await world.GetAsync()).Value.Trips;

        Assert.Equal(2, trips.Count);
        Assert.All(trips, trip => Assert.Equal(1, trip.ReceiptCount));
    }

    [Fact]
    public async Task Two_different_cities_are_two_trips()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var gbg = world.Shop("ICA Focus", "Göteborg", 57.7089m, 11.9746m);
        var malmo = world.Shop("ICA Malmö", "Malmö", 55.6050m, 13.0038m);

        world.ReadModel.Rows =
        [
            Row(gbg, 100.00m, new DateOnly(2026, 5, 12)),
            Row(malmo, 200.00m, new DateOnly(2026, 5, 12)),
        ];

        Assert.Equal(
            ["Göteborg", "Malmö"],
            (await world.GetAsync()).Value.Trips.OrderBy(trip => trip.City).Select(trip => trip.City));
    }

    [Fact]
    public async Task The_trips_come_back_most_recent_first()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var gbg = world.Shop("ICA Focus", "Göteborg", 57.7089m, 11.9746m);
        var malmo = world.Shop("ICA Malmö", "Malmö", 55.6050m, 13.0038m);

        world.ReadModel.Rows =
        [
            Row(gbg, 100.00m, new DateOnly(2026, 3, 1)),
            Row(malmo, 200.00m, new DateOnly(2026, 7, 1)),
        ];

        Assert.Equal(
            ["Malmö", "Göteborg"],
            (await world.GetAsync()).Value.Trips.Select(trip => trip.City));
    }

    [Fact]
    public async Task A_shop_with_no_coordinates_is_never_part_of_a_trip()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var unplaced = world.UnlocatedShop("Coop Konsum Visby", "Visby");
        world.ReadModel.Rows = [Row(unplaced, 250.00m, new DateOnly(2026, 5, 12))];

        Assert.Empty((await world.GetAsync()).Value.Trips);
    }

    [Fact]
    public async Task A_receipt_with_no_date_cannot_be_part_of_a_trip()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var shop = world.Shop("ICA Focus", "Göteborg", 57.7089m, 11.9746m);
        world.ReadModel.Rows = [Row(shop, 250.00m, date: null)];

        Assert.Empty((await world.GetAsync()).Value.Trips);
    }

    [Fact]
    public async Task Two_currencies_in_one_trip_leave_the_code_unstated()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var shop = world.Shop("ICA Focus", "Göteborg", 57.7089m, 11.9746m);

        world.ReadModel.Rows =
        [
            Row(shop, 100.00m, new DateOnly(2026, 5, 12)),
            Row(shop, 50.00m, new DateOnly(2026, 5, 13), currencyCode: "EUR"),
        ];

        Assert.Null(Assert.Single((await world.GetAsync()).Value.Trips).CurrencyCode);
    }

    [Fact]
    public async Task With_no_home_city_the_view_says_so_instead_of_an_empty_list()
    {
        var world = new World();
        world.Home.NotSet();

        var shop = world.Shop("ICA Focus", "Göteborg", 57.7089m, 11.9746m);
        world.ReadModel.Rows = [Row(shop, 100.00m, new DateOnly(2026, 5, 12))];

        var view = (await world.GetAsync()).Value;

        Assert.Empty(view.Trips);
        Assert.Equal(HomeCityAvailability.NotSet, view.HomeAvailability);
        Assert.Null(view.UnlocatedHomeCity);
    }

    [Fact]
    public async Task A_home_city_the_geocoder_has_not_placed_is_named_in_the_reason()
    {
        var world = new World();
        world.Home.NotYetLocated("Kiruna");

        var view = (await world.GetAsync()).Value;

        Assert.Empty(view.Trips);
        Assert.Equal(HomeCityAvailability.NotYetLocated, view.HomeAvailability);
        Assert.Equal("Kiruna", view.UnlocatedHomeCity);
    }

    [Fact]
    public async Task A_home_city_and_no_away_spending_is_available_with_no_trips()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var view = (await world.GetAsync()).Value;

        Assert.Empty(view.Trips);
        Assert.Equal(HomeCityAvailability.Available, view.HomeAvailability);
    }

    [Fact]
    public async Task The_read_is_scoped_to_the_caller()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        await world.GetAsync();

        Assert.Equal(Owner, world.ReadModel.LastRead);
        Assert.Equal(Owner, world.Home.LastRead);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new GetTrips(Guid.Empty));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static PlaceReceiptRow Row(
        MerchantId? merchant,
        decimal? total,
        DateOnly? date,
        string? currencyCode = "SEK") =>
        new(ReceiptId.New(), merchant, date, total, total is null ? null : currencyCode);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IPlacesInsightsReadModel>(ReadModel);
            services.AddSingleton<IMerchantRepository>(Merchants);
            services.AddSingleton<IHomeLocationReader>(Home);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakePlacesInsightsReadModel ReadModel { get; } = new();

        public FakeMerchantRepository Merchants { get; } = new();

        public FakeHomeLocationReader Home { get; } = new();

        public MerchantId Shop(string name, string city, decimal latitude, decimal longitude)
        {
            var merchant = Merchants.Existing(name, DateTimeOffset.UnixEpoch);

            merchant.DescribeAddress(address: null, postalCode: null, city, CountryCode.From("SE"));
            merchant.RecordGeocodeSuccess(latitude, longitude, DateTimeOffset.UnixEpoch);

            return merchant.Id;
        }

        public MerchantId UnlocatedShop(string name, string city)
        {
            var merchant = Merchants.Existing(name, DateTimeOffset.UnixEpoch);

            merchant.DescribeAddress(address: null, postalCode: null, city, CountryCode.From("SE"));

            return merchant.Id;
        }

        public Task<Result<TripsInsightsView>> GetAsync(CancellationToken cancellationToken = default) =>
            SendAsync(new GetTrips(Owner), cancellationToken);

        public Task<Result<TripsInsightsView>> SendAsync(
            GetTrips query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }

    private sealed class FakePlacesInsightsReadModel : IPlacesInsightsReadModel
    {
        public IReadOnlyList<PlaceReceiptRow> Rows { get; set; } = [];

        public Guid? LastRead { get; private set; }

        public Task<IReadOnlyList<PlaceReceiptRow>> ReadAsync(
            Guid userId,
            CancellationToken cancellationToken = default,
        DateOnly? from = null, DateOnly? to = null)
        {
            LastRead = userId;

            return Task.FromResult(Rows);
        }
    }

    private sealed class FakeHomeLocationReader : IHomeLocationReader
    {
        private HomeLocationLookup _lookup = HomeLocationLookup.NotSet;

        public Guid? LastRead { get; private set; }

        public void Set(HomeLocation location) => _lookup = HomeLocationLookup.Available(location);

        public void NotSet() => _lookup = HomeLocationLookup.NotSet;

        public void NotYetLocated(string city) => _lookup = HomeLocationLookup.NotYetLocated(city);

        public Task<HomeLocationLookup> FindAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            LastRead = userId;

            return Task.FromResult(_lookup);
        }
    }
}
