using Kvitton.Application.Budgets;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Budgets;

public class DeleteBudgetTests
{
    private static readonly Guid Caller = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000001");

    [Fact]
    public async Task The_budget_is_removed_and_the_deletion_committed()
    {
        var world = new World();

        var mine = Budget.Create(
            BudgetId.New(), Caller, null, BudgetPeriodType.Monthly,
            Money.From(1000m, "SEK"), new DateOnly(2026, 8, 1));
        world.Budgets.Budgets.Add(mine);

        var result = await world.DeleteAsync(new DeleteBudget(Caller, mine.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal(mine, Assert.Single(world.Budgets.Removed));
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Deleting_a_budget_that_is_not_the_callers_is_a_success_that_stages_nothing()
    {
        var world = new World();

        var theirs = Budget.Create(
            BudgetId.New(), Guid.NewGuid(), null, BudgetPeriodType.Monthly,
            Money.From(1000m, "SEK"), new DateOnly(2026, 8, 1));
        world.Budgets.Budgets.Add(theirs);

        foreach (var id in new[] { theirs.Id, BudgetId.New() })
        {
            var result = await world.DeleteAsync(new DeleteBudget(Caller, id));

            Assert.True(result.IsSuccess);
        }

        Assert.Empty(world.Budgets.Removed);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IBudgetRepository>(Budgets);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeBudgetRepository Budgets { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result> DeleteAsync(
            DeleteBudget command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
