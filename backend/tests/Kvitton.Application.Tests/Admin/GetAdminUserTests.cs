using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Tests.Receipts;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class GetAdminUserTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_id_is_admin_user_not_found()
    {
        var world = new World();

        var result = await world.GetAsync(Guid.NewGuid());

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.UserNotFound, result.Error);
    }

    [Fact]
    public async Task It_reads_the_account_for_the_current_month_and_instant()
    {
        var world = new World();

        var id = Guid.NewGuid();
        world.ReadModel.Details[id] = Detail(id);

        var view = (await world.GetAsync(id)).Value;

        Assert.Equal(id, view.UserId);
        Assert.Equal("chefen@kvitton.test", view.Email);
        Assert.Equal("2026-09", world.ReadModel.LastDetailPeriodKey);
        Assert.Equal(Now, world.ReadModel.LastDetailNowUtc);

        var confirmed = Assert.Single(
            view.ReceiptsByStatus,
            row => row.Status == ReceiptStatus.Confirmed);
        Assert.Equal(12, confirmed.Count);
    }

    private static AdminUserDetail Detail(Guid id) => new(
        id,
        "chefen@kvitton.test",
        EmailVerified: true,
        LockedOut: false,
        LockoutEndsAtUtc: null,
        FailedAccessAttempts: 0,
        Roles: ["Admin", "User"],
        Profile: new AdminUserProfile("Chefen", "sv", "SEK", "Göteborg", Now.AddMonths(-3), Now.AddDays(-1)),
        Quota: new AdminUserQuota("2026-09", CapOverride: 50, BonusPages: 0, PagesUsed: 8, PagesReserved: 0, EffectiveCap: 50, PagesRemaining: 42),
        ReceiptsByStatus: [new AdminUserReceiptStatusCount(ReceiptStatus.Confirmed, 12)],
        ReceiptTotal: 12);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminUserReadModel>(ReadModel);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminUserReadModel ReadModel { get; } = new();

        public Task<Result<AdminUserDetail>> GetAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new GetAdminUser(userId), cancellationToken);
    }
}
