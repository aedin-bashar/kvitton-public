using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Tests.Budgets;
using Kvitton.Domain.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class UpdateAdminCategoryTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-00000000000b");
    private static readonly DateTimeOffset Now = new(2026, 9, 22, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_id_is_admin_category_not_found_and_nothing_is_saved()
    {
        var world = new World();

        var result = await world.UpdateAsync(Command(CategoryId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.CategoryNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task A_personal_category_is_admin_category_not_found()
    {
        var world = new World();

        var personal = world.Categories.Seed(Category.CreatePersonal(
            CategoryId.New(), Guid.NewGuid(), "Fika", "Coffee break", "coffee", "#8b5e34"));

        var result = await world.UpdateAsync(Command(personal.Id));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.CategoryNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_edit_renames_recolours_and_audits_the_action()
    {
        var world = new World();

        var category = world.Categories.Seed(Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));

        var result = await world.UpdateAsync(new UpdateAdminCategory(
            Admin, "chefen@kvitton.test", "203.0.113.11", category.Id,
            "Mat & Livsmedel", "Food & Groceries", "cart-2", "#16a34a", IsActive: false));

        Assert.True(result.IsSuccess);
        Assert.Equal("Mat & Livsmedel", category.NameSv);
        Assert.Equal("Food & Groceries", category.NameEn);
        Assert.Equal("cart-2", category.IconName);
        Assert.Equal("#16a34a", category.ColorHex);
        Assert.False(category.IsActive);
        Assert.Equal(1, world.UnitOfWork.Saves);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.category.updated", entry.Action);
        Assert.Equal("Category", entry.TargetType);
        Assert.Equal(category.Id.ToString(), entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
    }

    [Fact]
    public async Task A_missing_name_is_refused_before_the_aggregate_is_touched()
    {
        var world = new World();

        var category = world.Categories.Seed(Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));

        var result = await world.UpdateAsync(new UpdateAdminCategory(
            Admin, "chefen@kvitton.test", "203.0.113.11", category.Id,
            NameSv: string.Empty, NameEn: "Groceries", IconName: "cart", ColorHex: "#0d9488", IsActive: true));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Equal("Livsmedel", category.NameSv);
    }

    private static UpdateAdminCategory Command(CategoryId id) => new(
        Admin, "chefen@kvitton.test", "203.0.113.11", id,
        "Mat & Livsmedel", "Food & Groceries", "cart-2", "#16a34a", IsActive: true);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminCategoryStore>(Categories);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminCategoryStore Categories { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<AdminCategorySummary>> UpdateAsync(
            UpdateAdminCategory command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
