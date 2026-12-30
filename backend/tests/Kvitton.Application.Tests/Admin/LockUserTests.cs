using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Identity;
using Kvitton.Application.Tests.Budgets;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class LockUserTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-000000000006");
    private static readonly DateTimeOffset Now = new(2026, 9, 20, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_id_is_admin_user_not_found_and_nothing_is_saved()
    {
        var world = new World();

        var result = await world.SendAsync(new LockUser(
            Admin, "chefen@kvitton.test", "203.0.113.9", Guid.NewGuid()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.UserNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
        Assert.Empty(world.Sessions.RevokedAllFor);
    }

    [Fact]
    public async Task The_account_is_locked_the_sessions_are_revoked_and_the_audit_row_is_staged()
    {
        var world = new World { Sessions = { RevokeCount = 3 } };
        var target = world.Identity.With(KvittonRoles.User);

        var result = await world.SendAsync(new LockUser(
            Admin, "chefen@kvitton.test", "203.0.113.9", target));

        Assert.True(result.IsSuccess);

        Assert.Equal(DateTimeOffset.MaxValue, world.Identity.Lockouts[target]);
        Assert.Equal(target, Assert.Single(world.Sessions.RevokedAllFor));

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.user.locked", entry.Action);
        Assert.Equal("User", entry.TargetType);
        Assert.Equal(target.ToString(), entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
        Assert.Equal("chefen@kvitton.test", entry.ActorEmail);
        Assert.Equal("203.0.113.9", entry.IpAddress);
        Assert.Equal(Now, entry.OccurredAtUtc);
        Assert.Contains("3", entry.Detail, StringComparison.Ordinal);

        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_admin_cannot_lock_their_own_account()
    {
        var world = new World();
        world.Identity.Accounts.Add(Admin);

        var result = await world.SendAsync(new LockUser(
            Admin, "chefen@kvitton.test", "203.0.113.9", Admin));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.CannotTargetSelf, result.Error);
        Assert.Empty(world.Identity.Lockouts);
        Assert.Empty(world.Sessions.RevokedAllFor);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task A_command_naming_no_target_is_validation_failed()
    {
        var world = new World();

        var result = await world.SendAsync(new LockUser(
            Admin, "chefen@kvitton.test", null, Guid.Empty));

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
            services.AddSingleton<IIdentityService>(Identity);
            services.AddSingleton<IRefreshTokenService>(Sessions);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminIdentityService Identity { get; } = new();

        public FakeSessionRevoker Sessions { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result> SendAsync(LockUser command, CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
