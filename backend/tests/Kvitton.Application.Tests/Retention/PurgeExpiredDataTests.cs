using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Retention;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Retention;

public class PurgeExpiredDataTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 6, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_receipt_cut_off_is_the_clock_less_the_retention_window()
    {
        var world = new World();

        await world.PurgeAsync();

        var (nowUtc, cutOff, _) = Assert.Single(world.Cleaner.Calls);

        Assert.Equal(Now, nowUtc);
        Assert.Equal(Now.AddDays(-Receipt.RetentionWindowDays), cutOff);
    }

    [Fact]
    public void The_retention_window_is_thirty_days()
    {
        Assert.Equal(30, Receipt.RetentionWindowDays);
    }

    [Fact]
    public async Task The_counts_come_straight_back_from_the_cleaner()
    {
        var world = new World();
        world.Cleaner.Answer = new ExpiredDataPurge(ReceiptsErased: 4, RefreshTokensErased: 11);

        var result = await world.PurgeAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(new PurgedExpiredData(4, 11), result.Value);
        Assert.False(result.Value.RemovedNothing);
    }

    [Fact]
    public async Task An_empty_sweep_reports_removing_nothing()
    {
        var world = new World();

        var result = await world.PurgeAsync();

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.RemovedNothing);
    }

    [Fact]
    public async Task The_cancellation_token_reaches_the_cleaner()
    {
        var world = new World();

        using var cancellation = new CancellationTokenSource();

        await world.PurgeAsync(cancellation.Token);

        var (_, _, token) = Assert.Single(world.Cleaner.Calls);

        Assert.Equal(cancellation.Token, token);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IExpiredDataCleaner>(Cleaner);
            services.AddSingleton<IClock>(new FixedClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeExpiredDataCleaner Cleaner { get; } = new();

        public async Task<Result<PurgedExpiredData>> PurgeAsync(
            CancellationToken cancellationToken = default) =>
            await _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new PurgeExpiredData(), cancellationToken);
    }

    private sealed class FakeExpiredDataCleaner : IExpiredDataCleaner
    {
        public List<(DateTimeOffset NowUtc, DateTimeOffset CutOff, CancellationToken Token)> Calls { get; } = [];

        public ExpiredDataPurge Answer { get; set; } = new(0, 0);

        public Task<ExpiredDataPurge> PurgeAsync(
            DateTimeOffset nowUtc,
            DateTimeOffset receiptsSoftDeletedBeforeUtc,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((nowUtc, receiptsSoftDeletedBeforeUtc, cancellationToken));

            return Task.FromResult(Answer);
        }
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTimeOffset now) => UtcNow = now;

        public DateTimeOffset UtcNow { get; }
    }
}
