using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Domain.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Categories;

public class ListCategoriesTests
{
    private static readonly Guid Caller = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000001");

    [Fact]
    public async Task Every_category_comes_back_in_sort_order()
    {
        var world = new World();

        world.Categories.Categories.Add(SystemCategory("drivmedel", "Drivmedel", "Fuel", 3));
        world.Categories.Categories.Add(SystemCategory("livsmedel", "Livsmedel", "Groceries", 1));
        world.Categories.Categories.Add(SystemCategory("ovrigt", "Övrigt", "Other", 16));

        var result = await world.ListAsync(Caller);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            ["livsmedel", "drivmedel", "ovrigt"],
            result.Value.Select(category => category.Key));
    }

    [Fact]
    public async Task Each_category_carries_both_names_the_colour_the_icon_and_the_key()
    {
        var world = new World();

        world.Categories.Categories.Add(Category.CreateSystem(
            new CategoryId(Category.FallbackId.Value),
            "livsmedel",
            "Livsmedel",
            "Groceries",
            "shopping-cart",
            "#0d9488",
            1));

        var category = Assert.Single((await world.ListAsync(Caller)).Value);

        Assert.Equal(Category.FallbackId.Value, category.Id);
        Assert.Equal("livsmedel", category.Key);
        Assert.Equal("Livsmedel", category.NameSv);
        Assert.Equal("Groceries", category.NameEn);
        Assert.Equal("shopping-cart", category.IconName);
        Assert.Equal("#0d9488", category.ColorHex);
        Assert.Equal(1, category.SortOrder);
    }

    [Fact]
    public async Task The_caller_is_threaded_through_to_the_query()
    {
        var world = new World();

        await world.ListAsync(Caller);

        Assert.Equal(Caller, Assert.Single(world.Categories.ListedFor));
    }

    [Fact]
    public async Task A_request_that_names_no_user_is_refused()
    {
        var world = new World();

        var result = await world.ListAsync(Guid.Empty);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static Category SystemCategory(string key, string nameSv, string nameEn, int sortOrder) =>
        Category.CreateSystem(
            new CategoryId(Guid.NewGuid()),
            key,
            nameSv,
            nameEn,
            "shopping-cart",
            "#0d9488",
            sortOrder);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<ICategoryRepository>(Categories);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeCategoryRepository Categories { get; } = new();

        public Task<Result<IReadOnlyList<CategorySummary>>> ListAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new ListCategories(userId), cancellationToken);
    }
}
