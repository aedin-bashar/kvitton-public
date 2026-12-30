using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Quotas;
using Kvitton.Application.Tests.Budgets;
using Kvitton.Domain.Quotas;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class GrantUserBonusPagesTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_id_is_admin_user_not_found_and_nothing_is_saved()
    {
        var world = new World();

        var result = await world.GrantAsync(new GrantUserBonusPages(
            Admin, "chefen@kvitton.test", "203.0.113.1", Guid.NewGuid(), Pages: 5));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.UserNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task Bonus_pages_are_cumulative_and_the_audit_row_names_the_grant()
    {
        var world = new World();

        var target = Guid.NewGuid();
        world.Users.Quotas[target] = Quota(target);

        var usage = UserQuotaUsage.Open(Guid.NewGuid(), target, "2026-09", Now);
        usage.GrantBonusPages(5, Now);
        world.UsageStore.Seed(usage);

        var result = await world.GrantAsync(new GrantUserBonusPages(
            Admin, "chefen@kvitton.test", "203.0.113.1", target, Pages: 10));

        Assert.True(result.IsSuccess);
        Assert.Equal(15, usage.BonusPages);
        Assert.Equal(1, world.UnitOfWork.Saves);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.user.bonus_pages_granted", entry.Action);
        Assert.Equal(target.ToString(), entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
        Assert.Contains("10", entry.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task A_grant_of_zero_or_fewer_pages_is_refused_and_nothing_is_saved(int pages)
    {
        var world = new World();

        var target = Guid.NewGuid();
        world.Users.Quotas[target] = Quota(target);

        var result = await world.GrantAsync(new GrantUserBonusPages(
            Admin, "chefen@kvitton.test", "203.0.113.1", target, pages));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    private static AdminUserQuota Quota(Guid userId) => new(
        "2026-09",
        CapOverride: null,
        BonusPages: 0,
        PagesUsed: 0,
        PagesReserved: 0,
        EffectiveCap: 25,
        PagesRemaining: 25);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminUserReadModel>(Users);
            services.AddSingleton<IUserQuotaUsageStore>(UsageStore);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminUserReadModel Users { get; } = new();

        public FakeUserQuotaUsageStore UsageStore { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<AdminUserQuota>> GrantAsync(
            GrantUserBonusPages command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
