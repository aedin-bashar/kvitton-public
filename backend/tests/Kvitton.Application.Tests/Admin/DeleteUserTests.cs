using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Privacy;
using Kvitton.Application.Tests.Budgets;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class DeleteUserTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-000000000009");
    private static readonly DateTimeOffset Now = new(2026, 9, 20, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_id_the_eraser_does_not_know_is_admin_user_not_found_and_nothing_is_saved()
    {
        var world = new World { Eraser = { AccountGone = true } };

        var result = await world.SendAsync(new DeleteUser(
            Admin, "chefen@kvitton.test", "203.0.113.9", Guid.NewGuid()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.UserNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task The_account_is_erased_and_the_audit_row_carries_the_counts_not_the_content()
    {
        var world = new World
        {
            Eraser = { Outcome = new AccountErasureOutcome("target@kvitton.test", 12, 9) },
        };

        var target = Guid.NewGuid();

        var result = await world.SendAsync(new DeleteUser(
            Admin, "chefen@kvitton.test", "203.0.113.9", target));

        Assert.True(result.IsSuccess);
        Assert.Equal(target, Assert.Single(world.Eraser.Erased));

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.user.deleted", entry.Action);
        Assert.Equal(target.ToString(), entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
        Assert.Contains("target@kvitton.test", entry.Detail, StringComparison.Ordinal);
        Assert.Contains("12", entry.Detail, StringComparison.Ordinal);
        Assert.Contains("9", entry.Detail, StringComparison.Ordinal);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_admin_cannot_delete_their_own_account()
    {
        var world = new World();

        var result = await world.SendAsync(new DeleteUser(
            Admin, "chefen@kvitton.test", null, Admin));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.CannotTargetSelf, result.Error);
        Assert.Empty(world.Eraser.Erased);
        Assert.Empty(world.AuditLog.Entries);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAccountEraser>(Eraser);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminAccountEraser Eraser { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result> SendAsync(DeleteUser command, CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
