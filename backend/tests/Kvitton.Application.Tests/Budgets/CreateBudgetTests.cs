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

public class CreateBudgetTests
{
    private static readonly Guid Caller = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000001");
    private static readonly CategoryId Groceries = new(Guid.Parse("c1000000-0000-4000-8000-000000000001"));
    private static readonly DateTimeOffset Now = new(2026, 8, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_budget_is_staged_under_the_caller_committed_and_answered_with_its_progress()
    {
        var world = new World();

        world.Receipts.Rows.Add(Row(new DateOnly(2026, 8, 3), 800m, Groceries));
        world.Receipts.Rows.Add(Row(new DateOnly(2026, 8, 10), 400m, Groceries));

        var result = await world.CreateAsync(new CreateBudget(
            Caller, Groceries, BudgetPeriodType.Monthly, 3000m, "SEK", new DateOnly(2026, 8, 1)));

        Assert.True(result.IsSuccess);
        Assert.Equal(3000m, result.Value.AmountLimit);
        Assert.Equal("SEK", result.Value.CurrencyCode);
        Assert.Equal(BudgetPeriodType.Monthly, result.Value.PeriodType);
        Assert.True(result.Value.IsActive);
        Assert.Equal(new DateOnly(2026, 8, 1), result.Value.PeriodStart);
        Assert.Equal(new DateOnly(2026, 9, 1), result.Value.PeriodEndExclusive);
        Assert.Equal(1200m, result.Value.Spent);
        Assert.Equal(1800m, result.Value.Remaining);
        Assert.False(result.Value.IsOverBudget);

        var staged = Assert.Single(world.Budgets.Added);
        Assert.Equal(Caller, staged.UserId);
        Assert.Equal(result.Value.Id, staged.Id.Value);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_period_total_budget_counts_every_category()
    {
        var world = new World();

        world.Receipts.Rows.Add(Row(new DateOnly(2026, 8, 4), 500m, Groceries));
        world.Receipts.Rows.Add(Row(new DateOnly(2026, 8, 6), 300m, category: null));

        var result = await world.CreateAsync(new CreateBudget(
            Caller, CategoryId: null, BudgetPeriodType.Monthly, 2000m, "SEK", new DateOnly(2026, 8, 1)));

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.CategoryId);
        Assert.Equal(800m, result.Value.Spent);
    }

    [Fact]
    public async Task Spend_before_the_start_date_does_not_count()
    {
        var world = new World();

        world.Receipts.Rows.Add(Row(new DateOnly(2026, 8, 2), 900m, Groceries));
        world.Receipts.Rows.Add(Row(new DateOnly(2026, 8, 12), 100m, Groceries));

        var result = await world.CreateAsync(new CreateBudget(
            Caller, Groceries, BudgetPeriodType.Monthly, 2000m, "SEK", new DateOnly(2026, 8, 10)));

        Assert.True(result.IsSuccess);
        Assert.Equal(100m, result.Value.Spent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    [InlineData(10.005)]
    public async Task A_limit_that_is_not_a_positive_two_place_amount_is_refused(double amountLimit)
    {
        var world = new World();

        var result = await world.CreateAsync(new CreateBudget(
            Caller, Groceries, BudgetPeriodType.Monthly, (decimal)amountLimit, "SEK", new DateOnly(2026, 8, 1)));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Budgets.Added);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Theory]
    [InlineData("")]
    [InlineData("KR")]
    [InlineData("kronor")]
    public async Task A_currency_that_is_not_three_letters_is_refused(string currencyCode)
    {
        var world = new World();

        var result = await world.CreateAsync(new CreateBudget(
            Caller, Groceries, BudgetPeriodType.Monthly, 1000m, currencyCode, new DateOnly(2026, 8, 1)));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task An_undefined_period_type_is_refused()
    {
        var world = new World();

        var result = await world.CreateAsync(new CreateBudget(
            Caller, Groceries, (BudgetPeriodType)9, 1000m, "SEK", new DateOnly(2026, 8, 1)));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_default_start_date_is_refused()
    {
        var world = new World();

        var result = await world.CreateAsync(new CreateBudget(
            Caller, Groceries, BudgetPeriodType.Monthly, 1000m, "SEK", default));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_request_that_names_no_user_is_refused()
    {
        var world = new World();

        var result = await world.CreateAsync(new CreateBudget(
            Guid.Empty, Groceries, BudgetPeriodType.Monthly, 1000m, "SEK", new DateOnly(2026, 8, 1)));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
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

        public Task<Result<BudgetView>> CreateAsync(
            CreateBudget command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
