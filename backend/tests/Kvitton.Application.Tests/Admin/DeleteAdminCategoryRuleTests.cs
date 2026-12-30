using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Tests.Budgets;
using Kvitton.Domain.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class DeleteAdminCategoryRuleTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-00000000000e");
    private static readonly DateTimeOffset Now = new(2026, 9, 25, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_id_is_admin_rule_not_found_not_a_silent_204()
    {
        var world = new World();

        var result = await world.DeleteAsync(new DeleteAdminCategoryRule(
            Admin, "chefen@kvitton.test", "203.0.113.14", CategoryRuleId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.RuleNotFound, result.Error);
        Assert.Empty(world.Rules.Removed);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task A_users_own_learned_rule_is_admin_rule_not_found()
    {
        var world = new World();

        var learned = world.Rules.Seed(CategoryRule.CreateUserRule(
            CategoryRuleId.New(), Guid.NewGuid(), CategoryId.New(), "ica maxi sickla", Now));

        var result = await world.DeleteAsync(new DeleteAdminCategoryRule(
            Admin, "chefen@kvitton.test", "203.0.113.14", learned.Id));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.RuleNotFound, result.Error);
        Assert.Empty(world.Rules.Removed);
    }

    [Fact]
    public async Task A_delete_removes_the_rule_and_audits_the_action()
    {
        var world = new World();

        var rule = world.Rules.Seed(CategoryRule.CreateSystem(
            CategoryRuleId.New(), CategoryId.New(), CategoryRuleMatchType.MerchantContains, "ica", 1, Now));

        var result = await world.DeleteAsync(new DeleteAdminCategoryRule(
            Admin, "chefen@kvitton.test", "203.0.113.14", rule.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, world.UnitOfWork.Saves);

        var removed = Assert.Single(world.Rules.Removed);
        Assert.Equal(rule.Id, removed.Id);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.rule.deleted", entry.Action);
        Assert.Equal("CategoryRule", entry.TargetType);
        Assert.Equal(rule.Id.ToString(), entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminCategoryRuleStore>(Rules);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminCategoryRuleStore Rules { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result> DeleteAsync(
            DeleteAdminCategoryRule command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
