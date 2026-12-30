using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class ClearReceiptLocationsTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 8, 27, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ClearedAt = UploadedAt.AddDays(40);

    [Fact]
    public async Task Every_located_receipt_of_the_caller_s_is_forgotten_and_counted()
    {
        var world = World.ForOneOwner();
        var located = new[] { world.AddLocated(), world.AddLocated(), world.AddLocated() };
        var bare = world.AddBare();

        var result = await world.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value.Count);
        Assert.All(located, receipt =>
        {
            Assert.Null(receipt.Latitude);
            Assert.Null(receipt.Longitude);
            Assert.Null(receipt.LocationSource);
            Assert.Null(receipt.LocationCapturedAtUtc);
        });
        Assert.Equal(UploadedAt, bare.UpdatedAtUtc);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_account_with_nothing_to_clear_gets_a_zero_and_still_commits()
    {
        var world = World.ForOneOwner();
        world.AddBare();
        world.AddBare();

        var result = await world.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.Count);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Another_account_s_located_receipts_are_left_alone()
    {
        var world = World.ForOneOwner();
        world.AddLocated();
        var stranger = world.AddLocatedFor(Guid.NewGuid());

        var result = await world.HandleAsync();

        Assert.Equal(1, result.Value.Count);
        Assert.Equal(59.3293m, stranger.Latitude);
        Assert.Equal(ReceiptLocationSource.DeviceGps, stranger.LocationSource);
    }

    [Fact]
    public async Task A_cleared_receipt_is_stamped_with_the_application_s_clock()
    {
        var world = World.ForOneOwner();
        var located = world.AddLocated();

        await world.HandleAsync();

        Assert.Equal(ClearedAt, located.UpdatedAtUtc);
    }

    [Fact]
    public async Task The_token_reaches_the_repository_and_the_commit()
    {
        using var cancellation = new CancellationTokenSource();
        var world = World.ForOneOwner();
        world.AddLocated();

        await world.HandleAsync(cancellation.Token);

        Assert.Equal(cancellation.Token, world.Repository.LastWithLocationToken);
        Assert.Equal(cancellation.Token, world.UnitOfWork.LastToken);
    }

    [Fact]
    public async Task A_caller_with_no_identity_is_refused()
    {
        var world = World.ForOneOwner();
        world.AddLocated();

        var result = await world.HandleAsync(userId: Guid.Empty);

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        private World(Guid owner)
        {
            Owner = owner;
            Repository = new FakeReceiptRepository();
            UnitOfWork = new FakeUnitOfWork(Repository);

            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IReceiptRepository>(Repository);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(ClearedAt));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public Guid Owner { get; }

        public FakeReceiptRepository Repository { get; }

        public FakeUnitOfWork UnitOfWork { get; }

        public static World ForOneOwner() => new(Guid.NewGuid());

        public Receipt AddLocated() => AddLocatedFor(Owner);

        public Receipt AddLocatedFor(Guid userId)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), userId, UploadedAt);

            receipt.RecordDeviceLocation(59.3293m, 18.0686m, UploadedAt.AddSeconds(2));

            Repository.Added.Add(receipt);

            return receipt;
        }

        public Receipt AddBare()
        {
            var receipt = Receipt.Upload(ReceiptId.New(), Owner, UploadedAt);

            Repository.Added.Add(receipt);

            return receipt;
        }

        public Task<Result<ClearedReceiptLocations>> HandleAsync(
            CancellationToken cancellationToken = default,
            Guid? userId = null) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(
                    new ClearReceiptLocations(userId ?? Owner),
                    cancellationToken);
    }
}
