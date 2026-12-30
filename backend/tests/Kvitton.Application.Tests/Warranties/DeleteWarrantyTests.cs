using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Warranties;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Warranties;

public class DeleteWarrantyTests
{
    private static readonly Guid Caller = Guid.Parse("a1a1a1a1-0000-4000-8000-000000000001");

    private static WarrantyTracking For(Guid user) =>
        WarrantyTracking.Create(
            WarrantyTrackingId.New(), user, ReceiptId.New(), null,
            "Stol", 12, new DateOnly(2026, 1, 1), null);

    [Fact]
    public async Task The_warranty_is_removed_and_the_deletion_committed()
    {
        var world = new World();
        var mine = For(Caller);
        world.Warranties.Warranties.Add(mine);

        var result = await world.DeleteAsync(new DeleteWarranty(Caller, mine.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal(mine, Assert.Single(world.Warranties.Removed));
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Deleting_a_warranty_that_is_not_the_callers_is_a_success_that_stages_nothing()
    {
        var world = new World();
        var theirs = For(Guid.NewGuid());
        world.Warranties.Warranties.Add(theirs);

        foreach (var id in new[] { theirs.Id, WarrantyTrackingId.New() })
        {
            var result = await world.DeleteAsync(new DeleteWarranty(Caller, id));

            Assert.True(result.IsSuccess);
        }

        Assert.Empty(world.Warranties.Removed);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IWarrantyRepository>(Warranties);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeWarrantyRepository Warranties { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result> DeleteAsync(
            DeleteWarranty command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
