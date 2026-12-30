using Kvitton.Application.Budgets;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Insights;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Budgets;

public class ListBudgetsTests
{
    private static readonly Guid Caller = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000001");
    private static readonly CategoryId Groceries = new(Guid.Parse("c1000000-0000-4000-8000-000000000001"));
    private static readonly CategoryId Fuel = new(Guid.Parse("c1000000-0000-4000-8000-000000000002"));
    private static readonly DateTimeOffset Now = new(2026, 8, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_account_with_no_budgets_gets_an_empty_list()
    {
        var world = new World();

        var result = await world.ListAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }

    [Fact]
    public async Task The_period_total_budget_comes_first_then_the_category_ones_by_start_date()
    {
        var world = new World();

        world.Budgets.Budgets.Add(Monthly(Fuel, 1500m, new DateOnly(2026, 7, 1)));
        world.Budgets.Budgets.Add(Monthly(Groceries, 4000m, new DateOnly(2026, 6, 1)));
        world.Budgets.Budgets.Add(Monthly(null, 9000m, new DateOnly(2026, 8, 1)));

        var result = await world.ListAsync();

        Assert.True(result.IsSuccess);
        Assert.Collection(
            result.Value,
            first => Assert.Null(first.CategoryId),
            second => Assert.Equal(Groceries.Value, second.CategoryId),
            third => Assert.Equal(Fuel.Value, third.CategoryId));
    }

    [Fact]
    public async Task Each_budget_is_measured_against_only_the_receipts_that_count_toward_it()
    {
        var world = new World();

        world.Budgets.Budgets.Add(Monthly(Groceries, 3000m, new DateOnly(2026, 8, 1)));
        world.Budgets.Budgets.Add(Monthly(null, 5000m, new DateOnly(2026, 8, 1)));

        world.Receipts.Rows.Add(Row(new DateOnly(2026, 8, 4), 1000m, Groceries));
        world.Receipts.Rows.Add(Row(new DateOnly(2026, 8, 9), 700m, Fuel));
        world.Receipts.Rows.Add(Row(new DateOnly(2026, 7, 30), 400m, Groceries));

        var result = await world.ListAsync();

        var groceries = result.Value.Single(view => view.CategoryId == Groceries.Value);
        Assert.Equal(1000m, groceries.Spent);
        Assert.Equal(2000m, groceries.Remaining);

        var total = result.Value.Single(view => view.CategoryId is null);
        Assert.Equal(1700m, total.Spent);
    }

    [Fact]
    public async Task Another_users_budgets_are_not_returned()
    {
        var world = new World();

        world.Budgets.Budgets.Add(Monthly(Groceries, 3000m, new DateOnly(2026, 8, 1)));
        var theirs = Budget.Create(
            BudgetId.New(), Guid.NewGuid(), null, BudgetPeriodType.Monthly,
            Money.From(3000m, "SEK"), new DateOnly(2026, 8, 1));
        world.Budgets.Budgets.Add(theirs);

        var result = await world.ListAsync();

        Assert.Single(result.Value);
    }

    private static Budget Monthly(CategoryId? category, decimal limit, DateOnly startDate) =>
        Budget.Create(
            BudgetId.New(), Caller, category, BudgetPeriodType.Monthly,
            Money.From(limit, "SEK"), startDate);

    private static SpendingReceiptRow Row(DateOnly date, decimal total, CategoryId? category) =>
        new(ReceiptId.New(), date, total, "SEK", category, MerchantId: null);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IBudgetRepository>(Budgets);
            services.AddSingleton<ISpendingInsightsReadModel>(Receipts);
            services.AddSingleton<IUnitOfWork>(new FakeUnitOfWork());
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeBudgetRepository Budgets { get; } = new();

        public FakeSpendingInsightsReadModel Receipts { get; } = new();

        public Task<Result<IReadOnlyList<BudgetView>>> ListAsync(
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new ListBudgets(Caller), cancellationToken);
    }
}
