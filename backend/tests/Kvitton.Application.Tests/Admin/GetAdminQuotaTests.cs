using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Tests.Receipts;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class GetAdminQuotaTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task It_reads_the_current_month()
    {
        var world = new World();

        _ = await world.GetAsync();

        Assert.Equal("2026-09", world.ReadModel.LastRead?.PeriodKey);
        Assert.Equal(Now, world.ReadModel.LastRead?.NowUtc);
    }

    [Fact]
    public async Task The_global_gauge_reports_remaining_pages_and_zero_once_the_provider_is_spent()
    {
        var world = new World();

        world.ReadModel.Data = world.ReadModel.Data with
        {
            Global = new AdminQuotaGauge(500, 470, 8, ProviderReportedExhausted: false, UsersWithUsage: 3, UsersAtCap: 1),
        };

        var open = (await world.GetAsync()).Value;
        Assert.Equal("2026-09", open.Global.PeriodKey);
        Assert.Equal(22, open.Global.RemainingPages);
        Assert.Equal(3, open.Global.UsersWithUsage);
        Assert.Equal(1, open.Global.UsersAtCap);

        world.ReadModel.Data = world.ReadModel.Data with
        {
            Global = world.ReadModel.Data.Global with { ProviderReportedExhausted = true },
        };

        var spent = (await world.GetAsync()).Value;
        Assert.Equal(0, spent.Global.RemainingPages);
        Assert.True(spent.Global.ProviderReportedExhausted);
    }

    [Fact]
    public async Task The_per_account_table_and_the_waiting_queue_pass_through_unchanged()
    {
        var world = new World();
        var userId = Guid.NewGuid();
        var receiptId = ReceiptId.New();

        world.ReadModel.Data = world.ReadModel.Data with
        {
            Users =
            [
                new AdminQuotaUserRow(
                    userId,
                    "anna@kvitton.test",
                    ["User"],
                    PagesUsed: 25,
                    PagesReserved: 0,
                    CapOverride: null,
                    BonusPages: 0,
                    EffectiveCap: 25,
                    WaitingCount: 1),
            ],
            WaitingQueue =
            [
                new AdminQuotaWaitingRow(
                    receiptId,
                    userId,
                    "anna@kvitton.test",
                    Now.AddDays(-2),
                    ReceiptWaitingReason.UserMonthlyCapReached,
                    Now.AddDays(5)),
            ],
        };

        var view = (await world.GetAsync()).Value;

        var user = Assert.Single(view.Users);
        Assert.Equal(userId, user.UserId);
        Assert.Equal(25, user.EffectiveCap);

        var waiting = Assert.Single(view.WaitingQueue);
        Assert.Equal(receiptId, waiting.ReceiptId);
        Assert.Equal(ReceiptWaitingReason.UserMonthlyCapReached, waiting.WaitingReason);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IAdminQuotaReadModel>(ReadModel);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminQuotaReadModel ReadModel { get; } = new();

        public Task<Result<AdminQuotaView>> GetAsync(CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new GetAdminQuota(), cancellationToken);
    }
}
