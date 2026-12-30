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

public class GetPlacesInsightsTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000f7");

    private static readonly HomeLocation Stockholm =
        new("Stockholm", "SE", 59.3293m, 18.0686m);

    [Fact]
    public async Task A_geocoded_shop_comes_back_as_a_pin_with_its_total_visits_and_dates()
    {
        var world = new World();

        var ica = world.Shop("ICA Maxi Lindhagen", "Stockholm", 59.3326m, 18.0075m);

        world.ReadModel.Rows =
        [
            Row(ica, 200.00m, new DateOnly(2026, 5, 2)),
            Row(ica, 284.00m, new DateOnly(2026, 7, 20)),
        ];

        var pin = Assert.Single((await world.GetAsync()).Value.Pins);

        Assert.Equal(ica, pin.MerchantId);
        Assert.Equal("ICA Maxi Lindhagen", pin.Name);
        Assert.Equal("Stockholm", pin.City);
        Assert.Equal("SE", pin.CountryCode);
        Assert.Equal(59.3326m, pin.Latitude);
        Assert.Equal(18.0075m, pin.Longitude);
        Assert.Equal(484.00m, pin.TotalSpent);
        Assert.Equal(2, pin.Visits);
        Assert.Equal(new DateOnly(2026, 5, 2), pin.FirstVisit);
        Assert.Equal(new DateOnly(2026, 7, 20), pin.LastVisit);
    }

    [Fact]
    public async Task The_pins_come_back_largest_spend_first()
    {
        var world = new World();

        var big = world.Shop("Elgiganten Kungens kurva", "Huddinge", 59.2710m, 17.9190m);
        var small = world.Shop("Pressbyrån Centralen", "Stockholm", 59.3300m, 18.0590m);

        world.ReadModel.Rows =
        [
            Row(small, 39.00m, new DateOnly(2026, 7, 1)),
            Row(big, 8990.00m, new DateOnly(2026, 7, 2)),
        ];

        var pins = (await world.GetAsync()).Value.Pins;

        Assert.Equal([big, small], pins.Select(pin => pin.MerchantId));
    }

    [Fact]
    public async Task A_shop_with_a_city_but_no_coordinates_is_a_place_and_not_a_pin()
    {
        var world = new World();

        var unplaced = world.UnlocatedShop("Coop Konsum Visby", "Visby");

        world.ReadModel.Rows = [Row(unplaced, 250.00m, new DateOnly(2026, 6, 12))];

        var view = (await world.GetAsync()).Value;

        Assert.Empty(view.Pins);
        Assert.Equal("Visby", Assert.Single(view.Cities).City);
        Assert.Equal(1, view.MerchantCount);
        Assert.Equal(0, view.MappedMerchantCount);
        Assert.Equal(1, view.ReceiptsWithoutCoordinates);
        Assert.Equal(0, view.ReceiptsWithoutCity);
        Assert.Equal(0, view.ReceiptsWithoutMerchant);
    }

    [Fact]
    public async Task A_receipt_with_no_merchant_is_in_the_total_and_nowhere_else()
    {
        var world = new World();

        var ica = world.Shop("ICA", "Stockholm", 59.33m, 18.06m);

        world.ReadModel.Rows =
        [
            Row(ica, 100.00m, new DateOnly(2026, 7, 1)),
            Row(merchant: null, 60.00m, new DateOnly(2026, 7, 2)),
        ];

        var view = (await world.GetAsync()).Value;

        Assert.Equal(160.00m, view.TotalSpent);
        Assert.Equal(2, view.ReceiptCount);
        Assert.Equal(1, view.ReceiptsWithoutMerchant);
        Assert.Equal(100.00m, Assert.Single(view.Pins).TotalSpent);
        Assert.Equal(1, Assert.Single(view.Cities).ReceiptCount);
    }

    [Fact]
    public async Task A_city_gathers_every_shop_that_carries_its_name()
    {
        var world = new World();

        var ica = world.Shop("ICA Maxi Lindhagen", "Stockholm", 59.3326m, 18.0075m);
        var espresso = world.Shop("Espresso House Odenplan", "Stockholm", 59.3428m, 18.0493m);
        var gateau = world.Shop("Gateau Kungsholmen", "Stockholm", 59.3312m, 18.0350m);

        world.ReadModel.Rows =
        [
            Row(ica, 1000.00m, new DateOnly(2026, 3, 4)),
            Row(ica, 240.00m, new DateOnly(2026, 7, 9)),
            Row(espresso, 55.00m, new DateOnly(2026, 5, 1)),
            Row(gateau, 120.00m, new DateOnly(2026, 8, 20)),
        ];

        var city = Assert.Single((await world.GetAsync()).Value.Cities);

        Assert.Equal("Stockholm", city.City);
        Assert.Equal("SE", city.CountryCode);
        Assert.Equal(3, city.MerchantCount);
        Assert.Equal(4, city.ReceiptCount);
        Assert.Equal(1415.00m, city.TotalSpent);
        Assert.Equal(new DateOnly(2026, 3, 4), city.FirstVisit);
        Assert.Equal(new DateOnly(2026, 8, 20), city.LastVisit);
    }

    [Fact]
    public async Task Cities_are_grouped_without_regard_to_case()
    {
        var world = new World();

        var one = world.Shop("Butik A", "Göteborg", 57.7089m, 11.9746m);
        var two = world.Shop("Butik B", "GÖTEBORG", 57.7000m, 11.9700m);

        world.ReadModel.Rows =
        [
            Row(one, 100.00m, new DateOnly(2026, 7, 1)),
            Row(two, 200.00m, new DateOnly(2026, 7, 2)),
        ];

        var city = Assert.Single((await world.GetAsync()).Value.Cities);

        Assert.Equal("Göteborg", city.City);
        Assert.Equal(2, city.MerchantCount);
        Assert.Equal(300.00m, city.TotalSpent);
    }

    [Fact]
    public async Task The_cities_come_back_largest_spend_first()
    {
        var world = new World();

        var sthlm = world.Shop("ICA Stockholm", "Stockholm", 59.33m, 18.06m);
        var gbg = world.Shop("ICA Göteborg", "Göteborg", 57.70m, 11.97m);

        world.ReadModel.Rows =
        [
            Row(gbg, 90.00m, new DateOnly(2026, 7, 1)),
            Row(sthlm, 4000.00m, new DateOnly(2026, 7, 2)),
        ];

        Assert.Equal(
            ["Stockholm", "Göteborg"],
            (await world.GetAsync()).Value.Cities.Select(city => city.City));
    }

    [Fact]
    public async Task A_receipt_with_no_date_still_counts_but_dates_no_visit()
    {
        var world = new World();

        var ica = world.Shop("ICA", "Stockholm", 59.33m, 18.06m);

        world.ReadModel.Rows =
        [
            Row(ica, 100.00m, new DateOnly(2026, 7, 10)),
            Row(ica, 40.00m, date: null),
        ];

        var pin = Assert.Single((await world.GetAsync()).Value.Pins);

        Assert.Equal(2, pin.Visits);
        Assert.Equal(140.00m, pin.TotalSpent);
        Assert.Equal(new DateOnly(2026, 7, 10), pin.FirstVisit);
        Assert.Equal(new DateOnly(2026, 7, 10), pin.LastVisit);
    }

    [Fact]
    public async Task A_shop_visited_only_on_undated_receipts_has_no_visit_dates()
    {
        var world = new World();

        var ica = world.Shop("ICA", "Stockholm", 59.33m, 18.06m);

        world.ReadModel.Rows = [Row(ica, 100.00m, date: null)];

        var pin = Assert.Single((await world.GetAsync()).Value.Pins);

        Assert.Null(pin.FirstVisit);
        Assert.Null(pin.LastVisit);
        Assert.Null(Assert.Single((await world.GetAsync()).Value.Cities).FirstVisit);
    }

    [Fact]
    public async Task The_distribution_buckets_each_pin_by_its_distance_from_home()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var local = world.Shop("ICA Maxi Lindhagen", "Stockholm", 59.3326m, 18.0075m);

        var nearby = world.Shop("ICA Uppsala", "Uppsala", 59.8586m, 17.6389m);

        var far = world.Shop("ICA Göteborg", "Göteborg", 57.7089m, 11.9746m);

        world.ReadModel.Rows =
        [
            Row(local, 500.00m, new DateOnly(2026, 7, 1)),
            Row(local, 100.00m, new DateOnly(2026, 7, 3)),
            Row(nearby, 300.00m, new DateOnly(2026, 7, 5)),
            Row(far, 900.00m, new DateOnly(2026, 7, 9)),
        ];

        var bands = (await world.GetAsync()).Value.DistanceFromHome;

        Assert.Equal(4, bands.Count);
        Assert.Equal(
            [DistanceBand.HomeArea, DistanceBand.Nearby, DistanceBand.Regional, DistanceBand.FarAfield],
            bands.Select(band => band.Band));

        var home = bands.Single(band => band.Band == DistanceBand.HomeArea);
        Assert.Equal(2, home.ReceiptCount);
        Assert.Equal(1, home.MerchantCount);
        Assert.Equal(600.00m, home.TotalSpent);
        Assert.Equal(0.0, home.MinKm);
        Assert.Equal(15.0, home.MaxKm);

        Assert.Equal(1, bands.Single(band => band.Band == DistanceBand.Nearby).MerchantCount);
        Assert.Equal(0, bands.Single(band => band.Band == DistanceBand.Regional).ReceiptCount);
        Assert.Equal(900.00m, bands.Single(band => band.Band == DistanceBand.FarAfield).TotalSpent);
        Assert.Null(bands.Single(band => band.Band == DistanceBand.FarAfield).MaxKm);
    }

    [Fact]
    public async Task Every_pin_carries_its_distance_from_home()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var ica = world.Shop("ICA Göteborg", "Göteborg", 57.7089m, 11.9746m);
        world.ReadModel.Rows = [Row(ica, 100.00m, new DateOnly(2026, 7, 1))];

        var pin = Assert.Single((await world.GetAsync()).Value.Pins);

        Assert.NotNull(pin.DistanceFromHomeKm);
        Assert.InRange(pin.DistanceFromHomeKm!.Value, 390.0, 410.0);
    }

    [Fact]
    public async Task With_no_home_city_the_distribution_is_empty_and_the_reason_is_given()
    {
        var world = new World();
        world.Home.NotSet();

        var ica = world.Shop("ICA", "Stockholm", 59.33m, 18.06m);
        world.ReadModel.Rows = [Row(ica, 100.00m, new DateOnly(2026, 7, 1))];

        var view = (await world.GetAsync()).Value;

        Assert.Empty(view.DistanceFromHome);
        Assert.Equal(HomeCityAvailability.NotSet, view.HomeAvailability);
        Assert.Null(view.UnlocatedHomeCity);
        Assert.Null(Assert.Single(view.Pins).DistanceFromHomeKm);
    }

    [Fact]
    public async Task A_home_city_the_geocoder_has_not_placed_is_named_in_the_reason()
    {
        var world = new World();
        world.Home.NotYetLocated("Kiruna");

        var view = (await world.GetAsync()).Value;

        Assert.Empty(view.DistanceFromHome);
        Assert.Equal(HomeCityAvailability.NotYetLocated, view.HomeAvailability);
        Assert.Equal("Kiruna", view.UnlocatedHomeCity);
    }

    [Fact]
    public async Task A_home_city_and_no_spending_is_four_empty_bands()
    {
        var world = new World();
        world.Home.Set(Stockholm);

        var bands = (await world.GetAsync()).Value.DistanceFromHome;

        Assert.Equal(4, bands.Count);
        Assert.All(bands, band => Assert.Equal(0, band.ReceiptCount));
        Assert.All(bands, band => Assert.Equal(0m, band.TotalSpent));
    }

    [Fact]
    public async Task Two_currencies_leave_the_code_unstated()
    {
        var world = new World();

        var ica = world.Shop("ICA", "Stockholm", 59.33m, 18.06m);

        world.ReadModel.Rows =
        [
            Row(ica, 100.00m, new DateOnly(2026, 7, 1)),
            Row(ica, 50.00m, new DateOnly(2026, 7, 2), currencyCode: "EUR"),
        ];

        Assert.Null((await world.GetAsync()).Value.CurrencyCode);
    }

    [Fact]
    public async Task An_account_with_nothing_confirmed_is_an_empty_map()
    {
        var world = new World();

        var view = (await world.GetAsync()).Value;

        Assert.Empty(view.Pins);
        Assert.Empty(view.Cities);
        Assert.Equal(0m, view.TotalSpent);
        Assert.Equal(0, view.ReceiptCount);
        Assert.Equal(0, view.MerchantCount);
    }

    [Fact]
    public async Task The_read_is_scoped_to_the_caller()
    {
        var world = new World();

        await world.GetAsync();

        Assert.Equal(Owner, world.ReadModel.LastRead);
        Assert.Equal(Owner, world.Home.LastRead);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new GetPlacesInsights(Guid.Empty));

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

        public Task<Result<PlacesInsightsView>> GetAsync(CancellationToken cancellationToken = default) =>
            SendAsync(new GetPlacesInsights(Owner), cancellationToken);

        public Task<Result<PlacesInsightsView>> SendAsync(
            GetPlacesInsights query,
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
