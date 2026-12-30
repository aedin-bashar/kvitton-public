using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class ListAdminCategoriesTests
{
    [Fact]
    public async Task An_empty_tree_is_an_answer_not_a_failure()
    {
        var world = new World();

        var result = await world.ListAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }

    [Fact]
    public async Task Every_system_category_the_read_model_answers_is_mapped()
    {
        var world = new World();

        var groceries = Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1);
        var fuel = Category.CreateSystem(
            CategoryId.New(), "drivmedel", "Drivmedel", "Fuel", "fuel", "#f97316", 2);
        world.Categories.Categories = [groceries, fuel];

        var result = await world.ListAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Count);

        var row = Assert.Single(result.Value, category => category.Id == groceries.Id.Value);
        Assert.Equal("livsmedel", row.Key);
        Assert.Equal("Livsmedel", row.NameSv);
        Assert.Equal("Groceries", row.NameEn);
        Assert.Equal("cart", row.IconName);
        Assert.Equal("#0d9488", row.ColorHex);
        Assert.Equal(1, row.SortOrder);
        Assert.True(row.IsActive);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminCategoryReadModel>(Categories);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminCategoryReadModel Categories { get; } = new();

        public Task<Result<IReadOnlyList<AdminCategorySummary>>> ListAsync(
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new ListAdminCategories(), cancellationToken);
    }
}
