using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Categories;

public class DeleteCategoryRuleTests
{
    private static readonly Guid Caller = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000001");

    private static readonly DateTimeOffset At = new(2026, 8, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_learned_rule_of_the_callers_is_removed_and_committed()
    {
        var world = new World();

        var rule = CategoryRule.CreateUserRule(
            CategoryRuleId.New(), Caller, new CategoryId(Guid.NewGuid()), "circle k", At);
        world.Rules.UserRules.Add(rule);

        var result = await world.DeleteAsync(rule.Id);

        Assert.True(result.IsSuccess);
        Assert.Same(rule, Assert.Single(world.Rules.Removed));
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_rule_that_is_not_the_callers_is_a_no_op_success()
    {
        var world = new World();

        var theirs = CategoryRule.CreateUserRule(
            CategoryRuleId.New(), Guid.NewGuid(), new CategoryId(Guid.NewGuid()), "willys", At);
        world.Rules.UserRules.Add(theirs);

        foreach (var id in new[] { theirs.Id, CategoryRuleId.New() })
        {
            var result = await world.DeleteAsync(id);

            Assert.True(result.IsSuccess);
        }

        Assert.Empty(world.Rules.Removed);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<ICategoryRuleRepository>(Rules);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeCategoryRuleRepository Rules { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result> DeleteAsync(
            CategoryRuleId id,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new DeleteCategoryRule(Caller, id), cancellationToken);
    }
}
