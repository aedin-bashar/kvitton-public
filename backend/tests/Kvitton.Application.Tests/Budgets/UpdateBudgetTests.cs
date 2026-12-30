using Kvitton.Application.Budgets;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Insights;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Budgets;

public class UpdateBudgetTests
{
    private static readonly Guid Caller = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000001");
    private static readonly CategoryId Groceries = new(Guid.Parse("c1000000-0000-4000-8000-000000000001"));
    private static readonly DateTimeOffset Now = new(2026, 8, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_edit_is_applied_committed_and_answered_with_fresh_progress()
    {
        var world = new World();

        var mine = Budget.Create(
            BudgetId.New(), Caller, Groceries, BudgetPeriodType.Monthly,
            Money.From(3000m, "SEK"), new DateOnly(2026, 8, 1));
        world.Budgets.Budgets.Add(mine);

        world.Receipts.Rows.Add(Row(new DateOnly(2026, 8, 5), 500m, category: null));

        var result = await world.UpdateAsync(new UpdateBudget(
            Caller, mine.Id, CategoryId: null, BudgetPeriodType.Weekly, 900m));

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.CategoryId);
        Assert.Equal(BudgetPeriodType.Weekly, result.Value.PeriodType);
        Assert.Equal(900m, result.Value.AmountLimit);
        Assert.Equal("SEK", result.Value.CurrencyCode);

        Assert.Equal(new DateOnly(2026, 8, 10), result.Value.PeriodStart);
        Assert.Equal(new DateOnly(2026, 8, 17), result.Value.PeriodEndExclusive);

        Assert.Null(mine.CategoryId);
        Assert.Equal(BudgetPeriodType.Weekly, mine.PeriodType);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_budget_that_is_not_the_callers_is_budget_not_found_and_nothing_is_saved()
    {
        var world = new World();

        var someoneElses = Budget.Create(
            BudgetId.New(), Guid.NewGuid(), null, BudgetPeriodType.Monthly,
            Money.From(1000m, "SEK"), new DateOnly(2026, 8, 1));
        world.Budgets.Budgets.Add(someoneElses);

        foreach (var id in new[] { someoneElses.Id, BudgetId.New() })
        {
            var result = await world.UpdateAsync(new UpdateBudget(
                Caller, id, null, BudgetPeriodType.Monthly, 1000m));

            Assert.True(result.IsFailure);
            Assert.Equal(BudgetErrors.NotFound, result.Error);
        }

        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_malformed_limit_is_refused_and_nothing_is_saved()
    {
        var world = new World();

        var mine = Budget.Create(
            BudgetId.New(), Caller, Groceries, BudgetPeriodType.Monthly,
            Money.From(3000m, "SEK"), new DateOnly(2026, 8, 1));
        world.Budgets.Budgets.Add(mine);

        var result = await world.UpdateAsync(new UpdateBudget(
            Caller, mine.Id, Groceries, BudgetPeriodType.Monthly, -1m));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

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
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeBudgetRepository Budgets { get; } = new();

        public FakeSpendingInsightsReadModel Receipts { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<BudgetView>> UpdateAsync(
            UpdateBudget command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
