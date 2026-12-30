using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Categories;

public class ListCategoryRulesTests
{
    private static readonly Guid Caller = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000001");

    [Fact]
    public async Task The_rows_come_back_and_the_caller_reaches_the_read()
    {
        var world = new World();

        world.Rules.Rows[Caller] =
        [
            new LearnedRuleRow(
                Guid.NewGuid(), "ICA Maxi", "ica maxi", Guid.NewGuid(),
                "Livsmedel", "Groceries", "#0d9488", "cart", 3,
                new DateTimeOffset(2026, 8, 27, 9, 0, 0, TimeSpan.Zero)),
        ];

        var result = await world.ListAsync(Caller);

        Assert.True(result.IsSuccess);
        Assert.Equal("ICA Maxi", Assert.Single(result.Value).MerchantName);
        Assert.Equal(Caller, Assert.Single(world.Rules.Reads));
    }

    [Fact]
    public async Task A_user_with_no_learned_rules_gets_an_empty_list_not_a_failure()
    {
        var world = new World();

        var result = await world.ListAsync(Caller);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }

    [Fact]
    public async Task A_request_that_names_no_user_is_refused()
    {
        var world = new World();

        var result = await world.ListAsync(Guid.Empty);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<ICategoryRuleReadModel>(Rules);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeCategoryRuleReadModel Rules { get; } = new();

        public Task<Result<IReadOnlyList<LearnedRuleRow>>> ListAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new ListCategoryRules(userId), cancellationToken);
    }
}
