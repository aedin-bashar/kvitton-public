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

public class SetUserQuotaCapTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_id_is_admin_user_not_found_and_nothing_is_saved()
    {
        var world = new World();

        var result = await world.SetAsync(new SetUserQuotaCap(
            Admin, "chefen@kvitton.test", "203.0.113.1", Guid.NewGuid(), CapPages: 30));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.UserNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
        Assert.Empty(world.UsageStore.Calls);
    }

    [Fact]
    public async Task The_cap_is_set_the_audit_row_is_staged_and_both_are_saved_together()
    {
        var world = new World();

        var target = Guid.NewGuid();
        world.Users.Quotas[target] = Quota(target);

        var result = await world.SetAsync(new SetUserQuotaCap(
            Admin, "chefen@kvitton.test", "203.0.113.1", target, CapPages: 40));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, world.UnitOfWork.Saves);

        var opened = Assert.Single(world.UsageStore.Calls);
        Assert.Equal(target, opened.UserId);
        Assert.Equal("2026-09", opened.PeriodKey);

        var usage = await world.UsageStore.FindOrOpenAsync(target, "2026-09", Now);
        Assert.Equal(40, usage.CapOverride);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.user.quota_cap_changed", entry.Action);
        Assert.Equal("User", entry.TargetType);
        Assert.Equal(target.ToString(), entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
        Assert.Equal("chefen@kvitton.test", entry.ActorEmail);
        Assert.Equal("203.0.113.1", entry.IpAddress);
        Assert.Equal(Now, entry.OccurredAtUtc);
        Assert.Contains("40", entry.Detail, StringComparison.Ordinal);

        Assert.Equal(2, world.Users.QuotaReadCount);
    }

    [Fact]
    public async Task Clearing_the_cap_passes_null_through_to_the_domain()
    {
        var world = new World();

        var target = Guid.NewGuid();
        world.Users.Quotas[target] = Quota(target);

        var usage = UserQuotaUsage.Open(Guid.NewGuid(), target, "2026-09", Now);
        usage.OverrideCap(50, Now);
        world.UsageStore.Seed(usage);

        await world.SetAsync(new SetUserQuotaCap(
            Admin, "chefen@kvitton.test", null, target, CapPages: null));

        Assert.Null(usage.CapOverride);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Contains("default", entry.Detail, StringComparison.Ordinal);
        Assert.Null(entry.IpAddress);
    }

    [Fact]
    public async Task A_negative_cap_is_refused_and_nothing_is_saved()
    {
        var world = new World();

        var target = Guid.NewGuid();
        world.Users.Quotas[target] = Quota(target);

        var result = await world.SetAsync(new SetUserQuotaCap(
            Admin, "chefen@kvitton.test", "203.0.113.1", target, CapPages: -1));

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

        public Task<Result<AdminUserQuota>> SetAsync(
            SetUserQuotaCap command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
