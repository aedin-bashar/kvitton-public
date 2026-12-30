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

public class GetSpendingByMerchantTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000e5");

    private static readonly DateTimeOffset Now = new(2026, 7, 14, 9, 41, 0, TimeSpan.Zero);

    private static readonly DateOnly JulyFirst = new(2026, 7, 1);
    private static readonly DateOnly JulyLast = new(2026, 7, 31);

    [Fact]
    public async Task Each_shop_comes_back_with_its_total_its_visits_and_its_average_basket()
    {
        var world = new World();

        var ica = world.Shop("ICA Maxi Lindhagen");

        world.ReadModel.Rows =
        [
            .. Enumerable
                .Range(0, 6)
                .Select(day => Row(new DateOnly(2026, 7, 2).AddDays(day), 200.00m, ica)),
            Row(new DateOnly(2026, 7, 20), 84.00m, ica),
        ];

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Merchants);

        Assert.Equal(ica, slice.MerchantId);
        Assert.Equal("ICA Maxi Lindhagen", slice.Name);
        Assert.Equal(1284.00m, slice.TotalSpent);
        Assert.Equal(7, slice.Visits);

        Assert.Equal(183.43m, slice.AverageBasket);
    }

    [Fact]
    public async Task The_shops_come_back_largest_spend_first()
    {
        var world = new World();

        var ica = world.Shop("ICA Maxi Lindhagen");
        var circleK = world.Shop("Circle K Bromma");
        var espresso = world.Shop("Espresso House");

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 1284.00m, ica),
            Row(new DateOnly(2026, 7, 3), 468.00m, espresso),
            Row(new DateOnly(2026, 7, 4), 989.00m, circleK),
        ];

        var slices = (await world.GetAsync(JulyFirst, JulyLast)).Value.Merchants;

        Assert.Equal([ica, circleK, espresso], slices.Select(slice => slice.MerchantId));
    }

    [Fact]
    public async Task A_shop_that_only_the_visit_ranking_keeps_is_returned_too()
    {
        var world = new World();

        var expensive = world.Shop("Elgiganten Kungens kurva");
        var café = world.Shop("Espresso House");

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 5000.00m, expensive),

            .. Enumerable
                .Range(0, 6)
                .Select(day => Row(new DateOnly(2026, 7, 10).AddDays(day), 78.00m, café)),
        ];

        var slices = (await world.GetAsync(JulyFirst, JulyLast, top: 1)).Value.Merchants;

        Assert.Equal(2, slices.Count);
        Assert.Equal(expensive, slices[0].MerchantId);
        Assert.Equal(café, slices[1].MerchantId);
        Assert.Equal(6, slices[1].Visits);
    }

    [Fact]
    public async Task A_shop_in_both_rankings_appears_once()
    {
        var world = new World();

        var ica = world.Shop("ICA Maxi Lindhagen");

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 500.00m, ica),
            Row(new DateOnly(2026, 7, 3), 500.00m, ica),
        ];

        Assert.Single((await world.GetAsync(JulyFirst, JulyLast, top: 5)).Value.Merchants);
    }

    [Fact]
    public async Task The_list_is_capped_and_the_count_says_what_was_left_out()
    {
        var world = new World();

        var shops = Enumerable
            .Range(0, 8)
            .Select(index => world.Shop($"Butik {index}"))
            .ToArray();

        world.ReadModel.Rows =
        [
            .. shops.Select((shop, index) =>
                Row(new DateOnly(2026, 7, 2), 100.00m * (index + 1), shop)),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast, top: 3)).Value;

        Assert.Equal(3, breakdown.Merchants.Count);
        Assert.Equal(8, breakdown.MerchantCount);
        Assert.Equal(shops[7], breakdown.Merchants[0].MerchantId);
    }

    [Fact]
    public async Task A_shop_first_visited_in_the_period_is_new_and_one_visited_before_it_is_not()
    {
        var world = new World();

        var old = world.Shop("ICA Maxi Lindhagen");
        var arrival = world.Shop("Gateau Kungsholmen");

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 200.00m, old),
            Row(new DateOnly(2026, 7, 14), 84.00m, arrival),
        ];

        world.ReadModel.FirstVisits =
        [
            new MerchantFirstVisit(old, new DateOnly(2025, 3, 9)),
            new MerchantFirstVisit(arrival, new DateOnly(2026, 7, 14)),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        var shop = Assert.Single(breakdown.NewMerchants);

        Assert.Equal(arrival, shop.MerchantId);
        Assert.Equal("Gateau Kungsholmen", shop.Name);
        Assert.Equal(new DateOnly(2026, 7, 14), shop.FirstVisit);
        Assert.Equal(1, breakdown.NewMerchantCount);
    }

    [Fact]
    public async Task A_new_shop_is_listed_even_when_it_is_nowhere_near_the_top()
    {
        var world = new World();

        var big = world.Shop("Elgiganten Kungens kurva");
        var bakery = world.Shop("Gateau Kungsholmen");

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 5000.00m, big),
            Row(new DateOnly(2026, 7, 14), 49.00m, bakery),
        ];

        world.ReadModel.FirstVisits =
        [
            new MerchantFirstVisit(big, new DateOnly(2024, 1, 1)),
            new MerchantFirstVisit(bakery, new DateOnly(2026, 7, 14)),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast, top: 1)).Value;

        Assert.Equal(big, Assert.Single(breakdown.Merchants).MerchantId);
        Assert.Equal(bakery, Assert.Single(breakdown.NewMerchants).MerchantId);
    }

    [Fact]
    public async Task The_new_shops_come_back_newest_first_and_capped()
    {
        var world = new World();

        var shops = Enumerable
            .Range(0, 4)
            .Select(index => world.Shop($"Ny butik {index}"))
            .ToArray();

        world.ReadModel.FirstVisits =
        [
            .. shops.Select((shop, index) =>
                new MerchantFirstVisit(shop, new DateOnly(2026, 7, 5 + index))),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast, top: 2)).Value;

        Assert.Equal([shops[3], shops[2]], breakdown.NewMerchants.Select(shop => shop.MerchantId));
        Assert.Equal(4, breakdown.NewMerchantCount);
    }

    [Fact]
    public async Task A_receipt_that_names_no_shop_is_in_the_total_and_in_no_slice()
    {
        var world = new World();

        var ica = world.Shop("ICA Maxi Lindhagen");

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 200.00m, ica),
            Row(new DateOnly(2026, 7, 9), 300.00m, merchant: null),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(500.00m, breakdown.TotalSpent);
        Assert.Equal(2, breakdown.ReceiptCount);
        Assert.Equal(1, breakdown.ReceiptsWithoutMerchant);
        Assert.Equal(1, breakdown.MerchantCount);
        Assert.Equal(200.00m, Assert.Single(breakdown.Merchants).TotalSpent);
    }

    [Fact]
    public async Task A_receipt_with_no_total_is_a_visit_that_adds_nothing()
    {
        var world = new World();

        var ica = world.Shop("ICA Maxi Lindhagen");

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 200.00m, ica),
            Row(new DateOnly(2026, 7, 9), total: null, ica),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        var slice = Assert.Single(breakdown.Merchants);

        Assert.Equal(200.00m, slice.TotalSpent);
        Assert.Equal(2, slice.Visits);
        Assert.Equal(100.00m, slice.AverageBasket);
        Assert.Equal(1, breakdown.ReceiptsWithoutTotal);
    }

    [Fact]
    public async Task A_period_with_nothing_in_it_has_no_shops_at_all()
    {
        var world = new World();

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(decimal.Zero, breakdown.TotalSpent);
        Assert.Equal(0, breakdown.ReceiptCount);
        Assert.Equal(0, breakdown.MerchantCount);
        Assert.Empty(breakdown.Merchants);
        Assert.Empty(breakdown.NewMerchants);
        Assert.Null(breakdown.CurrencyCode);
    }

    [Fact]
    public async Task A_shop_whose_row_cannot_be_resolved_keeps_its_figures_and_loses_its_name()
    {
        var world = new World();

        var missing = MerchantId.New();

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 2), 420.00m, missing)];

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Merchants);

        Assert.Equal(missing, slice.MerchantId);
        Assert.Equal(420.00m, slice.TotalSpent);
        Assert.Null(slice.Name);
    }

    [Fact]
    public async Task A_request_that_names_no_period_gets_the_month_the_clock_is_in()
    {
        var world = new World();

        var breakdown = (await world.SendAsync(
            new GetSpendingByMerchant(Owner, null, null, GetSpendingByMerchant.DefaultTop))).Value;

        Assert.Equal(JulyFirst, breakdown.From);
        Assert.Equal(JulyLast, breakdown.To);
    }

    [Fact]
    public async Task The_read_covers_the_period_alone_and_is_scoped_to_the_caller()
    {
        var world = new World();

        await world.GetAsync(JulyFirst, JulyLast);

        Assert.Equal(Owner, world.ReadModel.LastRead!.Value.UserId);
        Assert.Equal(JulyFirst, world.ReadModel.LastRead.Value.From);
        Assert.Equal(JulyLast, world.ReadModel.LastRead.Value.To);

        Assert.Equal(Owner, world.ReadModel.LastFirstVisitsRead);
    }

    [Fact]
    public async Task Only_the_shops_that_are_returned_are_looked_up_and_each_of_them_once()
    {
        var world = new World();

        var kept = world.Shop("Elgiganten Kungens kurva");
        var cut = world.Shop("Espresso House");

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 5000.00m, kept),
            Row(new DateOnly(2026, 7, 3), 10.00m, cut),
        ];

        world.ReadModel.FirstVisits =
        [
            new MerchantFirstVisit(kept, new DateOnly(2026, 7, 2)),
            new MerchantFirstVisit(cut, new DateOnly(2020, 1, 1)),
        ];

        await world.GetAsync(JulyFirst, JulyLast, top: 1);

        Assert.Equal([kept], Assert.Single(world.Merchants.ListedIds));
    }

    [Fact]
    public async Task Two_currencies_leave_the_code_unstated()
    {
        var world = new World();

        var ica = world.Shop("ICA Maxi Lindhagen");

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 100.00m, ica),
            Row(new DateOnly(2026, 7, 2), 50.00m, ica, currencyCode: "EUR"),
        ];

        Assert.Null((await world.GetAsync(JulyFirst, JulyLast)).Value.CurrencyCode);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new GetSpendingByMerchant(
            Guid.Empty,
            JulyFirst,
            JulyLast,
            GetSpendingByMerchant.DefaultTop));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_that_ends_before_it_starts_is_refused()
    {
        var world = new World();

        var result = await world.GetAsync(JulyLast, JulyFirst);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_half_stated_period_is_refused_rather_than_completed(bool hasFrom, bool hasTo)
    {
        var world = new World();

        var result = await world.SendAsync(new GetSpendingByMerchant(
            Owner,
            hasFrom ? JulyFirst : null,
            hasTo ? JulyLast : null,
            GetSpendingByMerchant.DefaultTop));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(GetSpendingByMerchant.MaximumTop + 1)]
    public async Task A_top_outside_the_range_is_refused(int top)
    {
        var world = new World();

        var result = await world.GetAsync(JulyFirst, JulyLast, top);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_starting_on_the_first_day_of_the_calendar_is_answered()
    {
        var world = new World();

        var result = await world.GetAsync(DateOnly.MinValue, JulyLast);

        Assert.True(result.IsSuccess);
        Assert.Equal(DateOnly.MinValue, result.Value.From);
    }

    private static SpendingReceiptRow Row(
        DateOnly date,
        decimal? total,
        MerchantId? merchant = null,
        string? currencyCode = "SEK") =>
        new(ReceiptId.New(), date, total, total is null ? null : currencyCode, CategoryId: null, merchant);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<ISpendingInsightsReadModel>(ReadModel);
            services.AddSingleton<IMerchantRepository>(Merchants);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeSpendingInsightsReadModel ReadModel { get; } = new();

        public FakeMerchantRepository Merchants { get; } = new();

        public MerchantId Shop(string name) => Merchants.Existing(name, Now).Id;

        public Task<Result<MerchantBreakdownView>> GetAsync(
            DateOnly from,
            DateOnly to,
            int top = GetSpendingByMerchant.DefaultTop,
            CancellationToken cancellationToken = default) =>
            SendAsync(new GetSpendingByMerchant(Owner, from, to, top), cancellationToken);

        public Task<Result<MerchantBreakdownView>> SendAsync(
            GetSpendingByMerchant query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }

    private sealed class FakeSpendingInsightsReadModel : ISpendingInsightsReadModel
    {
        public IReadOnlyList<SpendingReceiptRow> Rows { get; set; } = [];

        public IReadOnlyList<MerchantFirstVisit> FirstVisits { get; set; } = [];

        public (Guid UserId, DateOnly From, DateOnly To)? LastRead { get; private set; }

        public Guid? LastFirstVisitsRead { get; private set; }

        public Task<IReadOnlyList<SpendingReceiptRow>> ReadAsync(
            Guid userId,
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken = default)
        {
            LastRead = (userId, from, to);

            return Task.FromResult(Rows);
        }

        public Task<DateOnly?> ReadEarliestDateAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.Select(row => (DateOnly?)row.Date).Min());

        public Task<IReadOnlyList<MerchantFirstVisit>> ReadMerchantFirstVisitsAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            LastFirstVisitsRead = userId;

            return Task.FromResult(FirstVisits);
        }
    }
}
