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

public class GetItemPriceHistoryTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000f2");

    private static readonly DateTimeOffset Seen = new(2025, 3, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task One_shop_comes_back_as_the_line_the_chart_draws()
    {
        var world = new World();
        var ica = world.Shop("ICA Maxi Lindhagen");

        world.Purchases =
        [
            Purchase("ARLA MELLANMJÖLK 1,5L", new DateOnly(2026, 1, 12), 16.60m, ica),
            Purchase("ARLA MELLANMJÖLK 1,5L", new DateOnly(2026, 4, 3), 17.50m, ica),
            Purchase("Arla Mellanmjölk 1,5 l", new DateOnly(2026, 7, 20), 18.90m, ica),
        ];

        var view = (await world.GetAsync("arla mellanmjölk")).Value;

        Assert.Equal("arla mellanmjölk", view.NormalisedName);
        Assert.Equal("Arla Mellanmjölk 1,5 l", view.Label);
        Assert.Equal("SEK", view.CurrencyCode);
        Assert.Equal(3, view.TimesBought);
        Assert.Equal(new DateOnly(2026, 1, 12), view.FirstPurchase);
        Assert.Equal(new DateOnly(2026, 7, 20), view.LatestPurchase);
        Assert.Equal(16.60m, view.FirstUnitPrice);
        Assert.Equal(18.90m, view.LatestUnitPrice);
        Assert.Equal(16.60m, view.LowestUnitPrice);
        Assert.Equal(18.90m, view.HighestUnitPrice);
        Assert.Equal(13.9m, view.PriceChangePercent);

        var series = Assert.Single(view.Merchants);

        Assert.Equal(ica, series.MerchantId);
        Assert.Equal("ICA Maxi Lindhagen", series.Name);
        Assert.Equal(3, series.TimesBought);
        Assert.Equal(
            [new DateOnly(2026, 1, 12), new DateOnly(2026, 4, 3), new DateOnly(2026, 7, 20)],
            series.Points.Select(point => point.Date));
        Assert.Equal([16.60m, 17.50m, 18.90m], series.Points.Select(point => point.UnitPrice));
    }

    [Fact]
    public async Task With_no_shop_named_every_shop_is_its_own_series_cheapest_first()
    {
        var world = new World();

        var ica = world.Shop("ICA Maxi Lindhagen");
        var willys = world.Shop("Willys Hornsberg");
        var lidl = world.Shop("Lidl Kungsholmen");

        world.Purchases =
        [
            Purchase("MJÖLK", new DateOnly(2026, 7, 2), 18.90m, ica),
            Purchase("MJÖLK", new DateOnly(2026, 7, 9), 16.50m, willys),
            Purchase("MJÖLK", new DateOnly(2026, 7, 14), 17.20m, lidl),
        ];

        var view = (await world.GetAsync("mjölk")).Value;

        Assert.Equal([willys, lidl, ica], view.Merchants.Select(series => series.MerchantId));
        Assert.Equal(
            ["Willys Hornsberg", "Lidl Kungsholmen", "ICA Maxi Lindhagen"],
            view.Merchants.Select(series => series.Name));
        Assert.Equal([16.50m, 17.20m, 18.90m], view.Merchants.Select(series => series.LatestUnitPrice));
    }

    [Fact]
    public async Task The_shop_the_caller_named_is_what_the_read_is_scoped_to()
    {
        var world = new World();
        var ica = world.Shop("ICA Maxi Lindhagen");

        await world.GetAsync("mjölk", ica);

        Assert.Equal((Owner, "mjölk", (MerchantId?)ica), world.ReadModel.LastRead);
    }

    [Theory]
    [InlineData("arla mellanmjölk")]
    [InlineData("ARLA MELLANMJÖLK 1,5L")]
    [InlineData("Arla Mellanmj 1.5 l")]
    public async Task The_key_is_normalised_on_the_way_in(string asked)
    {
        var world = new World();

        var view = (await world.GetAsync(asked)).Value;

        Assert.Equal("arla mellanmjölk", view.NormalisedName);
        Assert.Equal("arla mellanmjölk", world.ReadModel.LastRead!.Value.NormalisedName);
    }

    [Fact]
    public async Task Two_purchases_on_one_day_are_one_point()
    {
        var world = new World();
        var ica = world.Shop("ICA Maxi Lindhagen");

        world.Purchases =
        [
            Purchase("MJÖLK", new DateOnly(2026, 7, 2), 18.90m, ica),
            Purchase("MJÖLK", new DateOnly(2026, 7, 2), 16.60m, ica),
        ];

        var view = (await world.GetAsync("mjölk")).Value;
        var series = Assert.Single(view.Merchants);

        Assert.Equal(2, series.TimesBought);
        Assert.Equal(16.60m, Assert.Single(series.Points).UnitPrice);
        Assert.Null(view.PriceChangePercent);
    }

    [Fact]
    public async Task A_purchase_with_no_unit_price_is_counted_and_is_on_no_chart()
    {
        var world = new World();
        var ica = world.Shop("ICA Maxi Lindhagen");

        world.Purchases =
        [
            Purchase("VARA", new DateOnly(2026, 7, 2), 18.90m, ica),
            new ItemPriceRow("VARA", ica, new DateOnly(2026, 7, 9), null, null, 46.00m, "SEK"),
        ];

        var view = (await world.GetAsync("vara")).Value;

        Assert.Equal(2, view.TimesBought);
        Assert.Equal(64.90m, view.TotalSpent);
        Assert.Equal(1, view.PurchasesWithoutUnitPrice);
        Assert.Single(Assert.Single(view.Merchants).Points);
    }

    [Fact]
    public async Task A_purchase_at_no_resolved_shop_is_counted_and_is_in_no_series()
    {
        var world = new World();
        var ica = world.Shop("ICA Maxi Lindhagen");

        world.Purchases =
        [
            Purchase("MJÖLK", new DateOnly(2026, 7, 2), 18.90m, ica),
            Purchase("MJÖLK", new DateOnly(2026, 7, 9), 17.00m, merchant: null),
        ];

        var view = (await world.GetAsync("mjölk")).Value;

        Assert.Equal(2, view.TimesBought);
        Assert.Equal(1, view.PurchasesWithoutMerchant);
        Assert.Equal(ica, Assert.Single(view.Merchants).MerchantId);

        Assert.Equal(-10.1m, view.PriceChangePercent);
    }

    [Fact]
    public async Task A_shop_with_no_readable_price_comes_last()
    {
        var world = new World();

        var priced = world.Shop("Willys Hornsberg");
        var unpriced = world.Shop("Lidl Kungsholmen");

        world.Purchases =
        [
            Purchase("MJÖLK", new DateOnly(2026, 7, 2), 16.50m, priced),
            new ItemPriceRow("MJÖLK", unpriced, new DateOnly(2026, 7, 9), null, null, 46.00m, "SEK"),
        ];

        var view = (await world.GetAsync("mjölk")).Value;

        Assert.Equal([priced, unpriced], view.Merchants.Select(series => series.MerchantId));
        Assert.Null(view.Merchants[1].LatestUnitPrice);
        Assert.Empty(view.Merchants[1].Points);
    }

    [Fact]
    public async Task An_item_never_bought_is_an_empty_history_and_not_a_refusal()
    {
        var result = await new World().GetAsync("kaviar");

        Assert.True(result.IsSuccess);
        Assert.Equal("kaviar", result.Value.NormalisedName);
        Assert.Null(result.Value.Label);
        Assert.Equal(0, result.Value.TimesBought);
        Assert.Empty(result.Value.Merchants);
    }

    [Fact]
    public async Task A_description_that_reduces_to_nothing_is_an_empty_history()
    {
        var world = new World();

        var result = await world.GetAsync("500 g");

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.NormalisedName);
        Assert.Empty(result.Value.Merchants);

        Assert.Null(world.ReadModel.LastRead);
    }

    [Fact]
    public async Task The_read_is_scoped_to_the_caller()
    {
        var world = new World();

        await world.GetAsync("mjölk");

        Assert.Equal(Owner, world.ReadModel.LastRead!.Value.UserId);
    }

    [Fact]
    public async Task Only_the_shops_with_a_series_are_looked_up()
    {
        var world = new World();

        var ica = world.Shop("ICA Maxi Lindhagen");
        world.Shop("Willys Hornsberg");

        world.Purchases =
        [
            Purchase("MJÖLK", new DateOnly(2026, 7, 2), 18.90m, ica),
            Purchase("MJÖLK", new DateOnly(2026, 7, 9), 17.90m, ica),
        ];

        await world.GetAsync("mjölk");

        Assert.Equal([ica], Assert.Single(world.Merchants.ListedIds));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_request_naming_no_item_is_refused(string key)
    {
        var result = await new World().GetAsync(key);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_key_longer_than_the_column_is_refused()
    {
        var result = await new World().GetAsync(new string('a', NormalisedItemName.MaxLength + 1));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static ItemPriceRow Purchase(
        string description,
        DateOnly date,
        decimal unitPrice,
        MerchantId? merchant) =>
        new(description, merchant, date, 1m, unitPrice, unitPrice, "SEK");

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IItemInsightsReadModel>(ReadModel);
            services.AddSingleton<IMerchantRepository>(Merchants);
            services.AddSingleton<IClock>(new FakeClock(Seen));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeItemInsightsReadModel ReadModel { get; } = new();

        public FakeMerchantRepository Merchants { get; } = new();

        public IReadOnlyList<ItemPriceRow> Purchases
        {
            get => ReadModel.Purchases;
            set => ReadModel.Purchases = value;
        }

        public MerchantId Shop(string name) => Merchants.Existing(name, Seen).Id;

        public Task<Result<ItemPriceHistoryView>> GetAsync(
            string normalisedName,
            MerchantId? merchantId = null,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(
                    new GetItemPriceHistory(Owner, normalisedName, merchantId),
                    cancellationToken);
    }

    private sealed class FakeItemInsightsReadModel : IItemInsightsReadModel
    {
        public IReadOnlyList<ItemPriceRow> Purchases { get; set; } = [];

        public (Guid UserId, string NormalisedName, MerchantId? MerchantId)? LastRead
        {
            get;
            private set;
        }

        public Task<IReadOnlyList<ItemLineRow>> ReadAsync(
            Guid userId,
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ItemLineRow>>([]);

        public Task<IReadOnlyList<ItemPriceRow>> ReadPriceHistoryAsync(
            Guid userId,
            string normalisedName,
            MerchantId? merchantId,
            CancellationToken cancellationToken = default,
        DateOnly? from = null, DateOnly? to = null)
        {
            LastRead = (userId, normalisedName, merchantId);

            return Task.FromResult(Purchases);
        }
    }
}
