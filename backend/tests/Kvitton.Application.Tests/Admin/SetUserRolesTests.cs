using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Identity;
using Kvitton.Application.Tests.Budgets;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class SetUserRolesTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-000000000008");
    private static readonly DateTimeOffset Now = new(2026, 9, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_id_is_admin_user_not_found_and_nothing_is_saved()
    {
        var world = new World();

        var result = await world.SendAsync(new SetUserRoles(
            Admin, "chefen@kvitton.test", "203.0.113.9", Guid.NewGuid(), [KvittonRoles.Admin]));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.UserNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task The_membership_becomes_exactly_the_set_and_the_audit_row_names_it()
    {
        var world = new World();
        var target = world.Identity.With(KvittonRoles.User);

        var result = await world.SendAsync(new SetUserRoles(
            Admin, "chefen@kvitton.test", "203.0.113.9", target, [KvittonRoles.User, KvittonRoles.Admin]));

        Assert.True(result.IsSuccess);
        Assert.Equal([KvittonRoles.User, KvittonRoles.Admin], world.Identity.Roles[target]);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.user.roles_changed", entry.Action);
        Assert.Contains("Admin", entry.Detail, StringComparison.Ordinal);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_empty_set_strips_every_role()
    {
        var world = new World();
        var target = world.Identity.With(KvittonRoles.User, KvittonRoles.Admin);

        var result = await world.SendAsync(new SetUserRoles(
            Admin, "chefen@kvitton.test", null, target, []));

        Assert.True(result.IsSuccess);
        Assert.Empty(world.Identity.Roles[target]);
        Assert.Contains("Removed every role", Assert.Single(world.AuditLog.Entries).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_admin_cannot_rewrite_their_own_roles()
    {
        var world = new World();
        world.Identity.Accounts.Add(Admin);
        world.Identity.Roles[Admin] = [KvittonRoles.Admin];

        var result = await world.SendAsync(new SetUserRoles(
            Admin, "chefen@kvitton.test", null, Admin, [KvittonRoles.User]));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.CannotTargetSelf, result.Error);
        Assert.Empty(world.Identity.RoleSetCalls);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task An_unknown_role_name_is_validation_failed()
    {
        var world = new World();
        var target = world.Identity.With(KvittonRoles.User);

        var result = await world.SendAsync(new SetUserRoles(
            Admin, "chefen@kvitton.test", null, target, ["Auditor"]));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Identity.RoleSetCalls);
    }

    [Fact]
    public async Task A_seeding_fault_surfaces_as_an_exception_not_a_client_error()
    {
        var world = new World();
        var target = world.Identity.With(KvittonRoles.User);
        world.Identity.RoleOutcomeOverride = RoleChangeResult.RoleNotFound();

        await Assert.ThrowsAsync<InvalidOperationException>(() => world.SendAsync(new SetUserRoles(
            Admin, "chefen@kvitton.test", null, target, [KvittonRoles.Admin])));

        Assert.Empty(world.AuditLog.Entries);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IIdentityService>(Identity);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminIdentityService Identity { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result> SendAsync(SetUserRoles command, CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
