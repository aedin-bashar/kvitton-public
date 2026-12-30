using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Tests.Budgets;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class UnlockUserTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-000000000007");
    private static readonly DateTimeOffset Now = new(2026, 9, 20, 8, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_id_is_admin_user_not_found()
    {
        var world = new World();

        var result = await world.SendAsync(new UnlockUser(
            Admin, "chefen@kvitton.test", "203.0.113.9", Guid.NewGuid()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.UserNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task The_lockout_is_cleared_and_the_audit_row_is_staged()
    {
        var world = new World();
        var target = world.Identity.With(KvittonRoles.User);

        var result = await world.SendAsync(new UnlockUser(
            Admin, "chefen@kvitton.test", "203.0.113.9", target));

        Assert.True(result.IsSuccess);

        Assert.Null(world.Identity.Lockouts[target]);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.user.unlocked", entry.Action);
        Assert.Equal(target.ToString(), entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_admin_may_unlock_their_own_account()
    {
        var world = new World();
        world.Identity.Accounts.Add(Admin);

        var result = await world.SendAsync(new UnlockUser(
            Admin, "chefen@kvitton.test", null, Admin));

        Assert.True(result.IsSuccess);
        Assert.Null(world.Identity.Lockouts[Admin]);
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

        public Task<Result> SendAsync(UnlockUser command, CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
