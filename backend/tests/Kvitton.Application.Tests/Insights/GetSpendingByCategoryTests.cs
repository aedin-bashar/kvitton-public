using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Insights;
using Kvitton.Application.Tests.Categories;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Insights;

public class GetSpendingByCategoryTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000e2");

    private static readonly DateTimeOffset Now = new(2026, 7, 14, 9, 41, 0, TimeSpan.Zero);

    private static readonly DateOnly JulyFirst = new(2026, 7, 1);
    private static readonly DateOnly JulyLast = new(2026, 7, 31);

    [Fact]
    public async Task Each_category_comes_back_with_its_total_its_count_and_its_share()
    {
        var world = new World();

        world.Categories.Categories.AddRange([Groceries(), Fuel()]);

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 600.00m, GroceriesId),
            Row(new DateOnly(2026, 7, 9), 200.00m, GroceriesId),
            Row(new DateOnly(2026, 7, 20), 200.00m, FuelId),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(1000.00m, breakdown.TotalSpent);
        Assert.Equal(3, breakdown.ReceiptCount);
        Assert.Equal("SEK", breakdown.CurrencyCode);

        var groceries = Assert.Single(breakdown.Categories, slice => slice.CategoryId == GroceriesId);

        Assert.Equal(800.00m, groceries.TotalSpent);
        Assert.Equal(2, groceries.ReceiptCount);
        Assert.Equal(80.0m, groceries.SharePercentage);
        Assert.Equal("Livsmedel", groceries.NameSv);
        Assert.Equal("Groceries", groceries.NameEn);
        Assert.Equal("livsmedel", groceries.Key);
        Assert.Equal("#0d9488", groceries.ColorHex);
        Assert.Equal("shopping-cart", groceries.IconName);
    }

    [Fact]
    public async Task The_shares_of_a_period_add_up_to_a_hundred()
    {
        var world = new World();

        world.Categories.Categories.AddRange([Groceries(), Fuel()]);

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 250.00m, GroceriesId),
            Row(new DateOnly(2026, 7, 9), 250.00m, FuelId),
            Row(new DateOnly(2026, 7, 20), 500.00m, null),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(100.0m, breakdown.Categories.Sum(slice => slice.SharePercentage!.Value));
    }

    [Fact]
    public async Task A_period_that_came_to_zero_has_no_shares()
    {
        var world = new World();

        world.Categories.Categories.Add(Groceries());

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 2), total: null, GroceriesId)];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        var slice = Assert.Single(breakdown.Categories);

        Assert.Equal(decimal.Zero, breakdown.TotalSpent);
        Assert.Equal(1, breakdown.ReceiptCount);
        Assert.Equal(1, breakdown.ReceiptsWithoutTotal);
        Assert.Equal(1, slice.ReceiptCount);
        Assert.Null(slice.SharePercentage);
    }

    [Fact]
    public async Task A_period_with_nothing_in_it_has_no_slices_at_all()
    {
        var world = new World();

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(decimal.Zero, breakdown.TotalSpent);
        Assert.Equal(0, breakdown.ReceiptCount);
        Assert.Empty(breakdown.Categories);
        Assert.Null(breakdown.CurrencyCode);
    }

    [Fact]
    public async Task A_category_carries_what_it_came_to_in_the_period_before_and_the_move()
    {
        var world = new World();

        world.Categories.Categories.Add(Groceries());

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 9), 751.00m, GroceriesId),
            Row(new DateOnly(2026, 6, 9), 411.00m, GroceriesId),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(new DateOnly(2026, 6, 1), breakdown.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 6, 30), breakdown.PreviousTo);

        var slice = Assert.Single(breakdown.Categories);

        Assert.Equal(751.00m, slice.TotalSpent);
        Assert.Equal(411.00m, slice.PreviousTotalSpent);
        Assert.Equal(1, slice.PreviousReceiptCount);
        Assert.Equal(340.00m, slice.ChangeAmount);

        Assert.Equal(82.7m, slice.ChangePercentage);
    }

    [Fact]
    public async Task A_category_that_has_fallen_to_nothing_is_still_a_slice()
    {
        var world = new World();

        world.Categories.Categories.AddRange([Groceries(), Fuel()]);

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 9), 100.00m, GroceriesId),
            Row(new DateOnly(2026, 6, 9), 1240.00m, FuelId),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        var fuel = Assert.Single(breakdown.Categories, slice => slice.CategoryId == FuelId);

        Assert.Equal(decimal.Zero, fuel.TotalSpent);
        Assert.Equal(0, fuel.ReceiptCount);
        Assert.Equal(0.0m, fuel.SharePercentage);
        Assert.Equal(1240.00m, fuel.PreviousTotalSpent);
        Assert.Equal(-1240.00m, fuel.ChangeAmount);
        Assert.Equal(-100.0m, fuel.ChangePercentage);
    }

    [Fact]
    public async Task A_category_with_nothing_behind_it_has_a_change_in_money_but_not_in_per_cent()
    {
        var world = new World();

        world.Categories.Categories.Add(Groceries());

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 9), 500.00m, GroceriesId)];

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Categories);

        Assert.Equal(decimal.Zero, slice.PreviousTotalSpent);
        Assert.Equal(500.00m, slice.ChangeAmount);
        Assert.Null(slice.ChangePercentage);
    }

    [Fact]
    public async Task Receipts_nothing_ever_filed_are_one_slice_that_names_no_category()
    {
        var world = new World();

        world.Categories.Categories.Add(Groceries());

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 800.00m, GroceriesId),
            Row(new DateOnly(2026, 7, 9), 150.00m, null),
            Row(new DateOnly(2026, 7, 20), 50.00m, null),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        var unfiled = Assert.Single(breakdown.Categories, slice => slice.CategoryId is null);

        Assert.Equal(200.00m, unfiled.TotalSpent);
        Assert.Equal(2, unfiled.ReceiptCount);
        Assert.Equal(20.0m, unfiled.SharePercentage);
        Assert.Null(unfiled.Key);
        Assert.Null(unfiled.NameSv);
        Assert.Null(unfiled.NameEn);
        Assert.Null(unfiled.ColorHex);
        Assert.Null(unfiled.IconName);
    }

    [Fact]
    public async Task The_fallback_category_is_a_slice_of_its_own_and_not_the_unfiled_one()
    {
        var world = new World();

        world.Categories.Categories.Add(Other());

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 300.00m, Category.FallbackId),
            Row(new DateOnly(2026, 7, 9), 700.00m, null),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(2, breakdown.Categories.Count);

        var fallback = Assert.Single(
            breakdown.Categories,
            slice => slice.CategoryId == Category.FallbackId);

        Assert.Equal("Övrigt", fallback.NameSv);
        Assert.Equal(300.00m, fallback.TotalSpent);

        var unfiled = Assert.Single(breakdown.Categories, slice => slice.CategoryId is null);

        Assert.Equal(700.00m, unfiled.TotalSpent);
    }

    [Fact]
    public async Task The_slices_come_back_largest_first()
    {
        var world = new World();

        world.Categories.Categories.AddRange([Groceries(), Fuel(), Other()]);

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 100.00m, OtherId),
            Row(new DateOnly(2026, 7, 9), 900.00m, GroceriesId),
            Row(new DateOnly(2026, 7, 20), 400.00m, FuelId),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(
            [GroceriesId, FuelId, OtherId],
            breakdown.Categories.Select(slice => slice.CategoryId));
    }

    [Fact]
    public async Task A_tie_is_broken_by_key_so_the_order_does_not_move()
    {
        var forwards = new World();
        forwards.Categories.Categories.AddRange([Groceries(), Fuel()]);
        forwards.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 500.00m, GroceriesId),
            Row(new DateOnly(2026, 7, 9), 500.00m, FuelId),
        ];

        var backwards = new World();
        backwards.Categories.Categories.AddRange([Groceries(), Fuel()]);
        backwards.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 9), 500.00m, FuelId),
            Row(new DateOnly(2026, 7, 2), 500.00m, GroceriesId),
        ];

        Assert.Equal(
            [FuelId, GroceriesId],
            (await forwards.GetAsync(JulyFirst, JulyLast)).Value.Categories
                .Select(slice => slice.CategoryId));

        Assert.Equal(
            [FuelId, GroceriesId],
            (await backwards.GetAsync(JulyFirst, JulyLast)).Value.Categories
                .Select(slice => slice.CategoryId));
    }

    [Fact]
    public async Task The_unfiled_slice_sorts_after_a_category_it_ties_with()
    {
        var world = new World();

        world.Categories.Categories.Add(Groceries());

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 500.00m, null),
            Row(new DateOnly(2026, 7, 9), 500.00m, GroceriesId),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(GroceriesId, breakdown.Categories[0].CategoryId);
        Assert.Null(breakdown.Categories[1].CategoryId);
    }

    [Fact]
    public async Task A_receipt_with_no_total_is_counted_in_its_category_and_adds_nothing()
    {
        var world = new World();

        world.Categories.Categories.Add(Groceries());

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 300.00m, GroceriesId),
            Row(new DateOnly(2026, 7, 9), total: null, GroceriesId),
        ];

        var breakdown = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        var slice = Assert.Single(breakdown.Categories);

        Assert.Equal(300.00m, slice.TotalSpent);
        Assert.Equal(2, slice.ReceiptCount);
        Assert.Equal(1, breakdown.ReceiptsWithoutTotal);
    }

    [Fact]
    public async Task A_retired_personal_category_still_names_its_slice()
    {
        var world = new World();

        var retired = Category.CreatePersonal(
            new CategoryId(Guid.Parse("c2000000-0000-4000-8000-000000000009")),
            Owner,
            "Fika på jobbet",
            "Office coffee",
            "coffee",
            "#ec4899");

        retired.Edit("Fika på jobbet", "Office coffee", "coffee", "#ec4899", isActive: false);

        world.Categories.Categories.Add(retired);

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 2), 120.00m, retired.Id)];

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Categories);

        Assert.Equal("Fika på jobbet", slice.NameSv);
        Assert.Equal(120.00m, slice.TotalSpent);
    }

    [Fact]
    public async Task A_category_row_that_cannot_be_resolved_keeps_its_figures_and_loses_its_label()
    {
        var world = new World();

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 2), 420.00m, GroceriesId)];

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Categories);

        Assert.Equal(GroceriesId, slice.CategoryId);
        Assert.Equal(420.00m, slice.TotalSpent);
        Assert.Equal(100.0m, slice.SharePercentage);
        Assert.Null(slice.NameSv);
    }

    [Fact]
    public async Task A_request_that_names_no_period_gets_the_month_the_clock_is_in()
    {
        var world = new World();

        var breakdown = (await world.SendAsync(new GetSpendingByCategory(Owner, null, null))).Value;

        Assert.Equal(JulyFirst, breakdown.From);
        Assert.Equal(JulyLast, breakdown.To);
        Assert.Equal(new DateOnly(2026, 6, 1), breakdown.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 6, 30), breakdown.PreviousTo);
    }

    [Fact]
    public async Task Both_reads_are_scoped_to_the_caller_and_the_span_covers_both_periods()
    {
        var world = new World();

        await world.GetAsync(JulyFirst, JulyLast);

        Assert.Equal(Owner, world.ReadModel.LastRead!.Value.UserId);
        Assert.Equal(new DateOnly(2026, 6, 1), world.ReadModel.LastRead.Value.From);
        Assert.Equal(JulyLast, world.ReadModel.LastRead.Value.To);

        Assert.Equal(Owner, Assert.Single(world.Categories.ListedFor));
    }

    [Fact]
    public async Task Two_currencies_leave_the_code_unstated()
    {
        var world = new World();

        world.Categories.Categories.Add(Groceries());

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 100.00m, GroceriesId),
            Row(new DateOnly(2026, 7, 2), 50.00m, GroceriesId, currencyCode: "EUR"),
        ];

        Assert.Null((await world.GetAsync(JulyFirst, JulyLast)).Value.CurrencyCode);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(
            new GetSpendingByCategory(Guid.Empty, JulyFirst, JulyLast));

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

        var result = await world.SendAsync(new GetSpendingByCategory(
            Owner,
            hasFrom ? JulyFirst : null,
            hasTo ? JulyLast : null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_starting_on_the_first_day_of_the_calendar_is_refused()
    {
        var world = new World();

        var result = await world.GetAsync(DateOnly.MinValue, JulyLast);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static readonly CategoryId GroceriesId =
        new(Guid.Parse("c1000000-0000-4000-8000-000000000001"));

    private static readonly CategoryId FuelId =
        new(Guid.Parse("c1000000-0000-4000-8000-000000000002"));

    private static readonly CategoryId OtherId = Category.FallbackId;

    private static Category Groceries() => Category.CreateSystem(
        GroceriesId, "livsmedel", "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1);

    private static Category Fuel() => Category.CreateSystem(
        FuelId, "drivmedel", "Drivmedel", "Fuel", "fuel", "#f59e0b", 3);

    private static Category Other() => Category.CreateSystem(
        OtherId, "ovrigt", "Övrigt", "Other", "dots", "#cbd5e1", 16);

    private static SpendingReceiptRow Row(
        DateOnly date,
        decimal? total,
        CategoryId? category = null,
        string? currencyCode = "SEK") =>
        new(ReceiptId.New(), date, total, total is null ? null : currencyCode, category, MerchantId: null);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<ISpendingInsightsReadModel>(ReadModel);
            services.AddSingleton<ICategoryRepository>(Categories);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeSpendingInsightsReadModel ReadModel { get; } = new();

        public FakeCategoryRepository Categories { get; } = new();

        public Task<Result<CategoryBreakdownView>> GetAsync(
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken = default) =>
            SendAsync(new GetSpendingByCategory(Owner, from, to), cancellationToken);

        public Task<Result<CategoryBreakdownView>> SendAsync(
            GetSpendingByCategory query,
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

        public (Guid UserId, DateOnly From, DateOnly To)? LastRead { get; private set; }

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
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MerchantFirstVisit>>([]);
    }
}
