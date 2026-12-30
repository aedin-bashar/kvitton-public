using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Domain.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Categories;

public class UpdateCategoryTests
{
    private static readonly Guid Caller = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000001");

    [Fact]
    public async Task The_edit_is_applied_and_committed()
    {
        var world = new World();

        var mine = Category.CreatePersonal(
            CategoryId.New(), Caller, "Fika", "Coffee", "coffee", "#64748b");
        world.Categories.Categories.Add(mine);

        var result = await world.UpdateAsync(new UpdateCategory(
            Caller, mine.Id, "Fika på jobbet", "Coffee at work", "cup", "#0d9488", IsActive: false));

        Assert.True(result.IsSuccess);
        Assert.Equal("Fika på jobbet", result.Value.NameSv);
        Assert.Equal("#0d9488", result.Value.ColorHex);
        Assert.False(result.Value.IsActive);
        Assert.Equal("Fika på jobbet", mine.NameSv);
        Assert.False(mine.IsActive);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_category_that_is_not_the_callers_is_category_not_found_and_nothing_is_saved()
    {
        var world = new World();

        var system = Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1);
        var someoneElses = Category.CreatePersonal(
            CategoryId.New(), Guid.NewGuid(), "Deras", "Theirs", "tag", "#111111");
        world.Categories.Categories.Add(system);
        world.Categories.Categories.Add(someoneElses);

        foreach (var id in new[] { system.Id, someoneElses.Id, CategoryId.New() })
        {
            var result = await world.UpdateAsync(new UpdateCategory(
                Caller, id, "X", "X", "x", "#000000", IsActive: true));

            Assert.True(result.IsFailure);
            Assert.Equal(CategoryErrors.NotFound, result.Error);
        }

        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_body_that_is_not_a_whole_category_is_refused()
    {
        var world = new World();

        var mine = Category.CreatePersonal(
            CategoryId.New(), Caller, "Fika", "Coffee", "coffee", "#64748b");
        world.Categories.Categories.Add(mine);

        var result = await world.UpdateAsync(new UpdateCategory(
            Caller, mine.Id, "", "Coffee", "coffee", "#64748b", IsActive: true));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<ICategoryRepository>(Categories);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeCategoryRepository Categories { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<CategorySummary>> UpdateAsync(
            UpdateCategory command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
