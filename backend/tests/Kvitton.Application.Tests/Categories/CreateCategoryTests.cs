using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Categories;

public class CreateCategoryTests
{
    private static readonly Guid Caller = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000001");

    [Fact]
    public async Task A_personal_category_is_staged_under_the_caller_and_committed()
    {
        var world = new World();

        var result = await world.CreateAsync(new CreateCategory(
            Caller, "Fika på jobbet", "Coffee at work", "coffee", "#64748b"));

        Assert.True(result.IsSuccess);
        Assert.Equal("Fika på jobbet", result.Value.NameSv);
        Assert.False(result.Value.IsSystem);
        Assert.True(result.Value.IsActive);

        var staged = Assert.Single(world.Categories.Added);
        Assert.Equal(Caller, staged.UserId);
        Assert.Equal(result.Value.Id, staged.Id.Value);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Theory]
    [InlineData("", "Coffee", "coffee", "#64748b")]
    [InlineData("Fika", "", "coffee", "#64748b")]
    [InlineData("Fika", "Coffee", "", "#64748b")]
    [InlineData("Fika", "Coffee", "coffee", "teal")]
    [InlineData("Fika", "Coffee", "coffee", "#6L748b")]
    public async Task A_body_that_is_not_a_whole_category_is_refused_and_nothing_is_staged(
        string nameSv,
        string nameEn,
        string iconName,
        string colorHex)
    {
        var world = new World();

        var result = await world.CreateAsync(new CreateCategory(
            Caller, nameSv, nameEn, iconName, colorHex));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Categories.Added);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_request_that_names_no_user_is_refused()
    {
        var world = new World();

        var result = await world.CreateAsync(new CreateCategory(
            Guid.Empty, "Fika", "Coffee", "coffee", "#64748b"));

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
            services.AddSingleton<ICategoryRepository>(Categories);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeCategoryRepository Categories { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<CategorySummary>> CreateAsync(
            CreateCategory command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
