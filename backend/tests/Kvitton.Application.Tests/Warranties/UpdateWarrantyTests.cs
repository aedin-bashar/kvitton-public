using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Warranties;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Warranties;

public class UpdateWarrantyTests
{
    private static readonly Guid Caller = Guid.Parse("a1a1a1a1-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 8, 15, 12, 0, 0, TimeSpan.Zero);

    private static WarrantyTracking Mine() =>
        WarrantyTracking.Create(
            WarrantyTrackingId.New(), Caller, ReceiptId.New(), null,
            "Kaffebryggare", 24, new DateOnly(2026, 1, 15), null);

    [Fact]
    public async Task The_edit_is_applied_committed_and_answered_with_a_recomputed_expiry()
    {
        var world = new World();
        var mine = Mine();
        world.Warranties.Warranties.Add(mine);

        var result = await world.UpdateAsync(new UpdateWarranty(
            Caller, mine.Id, "Espressomaskin", 36, "utökad garanti"));

        Assert.True(result.IsSuccess);
        Assert.Equal("Espressomaskin", result.Value.ProductName);
        Assert.Equal(36, result.Value.WarrantyMonths);
        Assert.Equal("utökad garanti", result.Value.Note);
        Assert.Equal(new DateOnly(2026, 1, 15), result.Value.PurchaseDate);
        Assert.Equal(new DateOnly(2029, 1, 15), result.Value.ExpiresOn);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_warranty_that_is_not_the_callers_is_warranty_not_found_and_nothing_is_saved()
    {
        var world = new World();
        var theirs = WarrantyTracking.Create(
            WarrantyTrackingId.New(), Guid.NewGuid(), ReceiptId.New(), null,
            "Stol", 12, new DateOnly(2026, 1, 1), null);
        world.Warranties.Warranties.Add(theirs);

        foreach (var id in new[] { theirs.Id, WarrantyTrackingId.New() })
        {
            var result = await world.UpdateAsync(new UpdateWarranty(Caller, id, "Stol", 12, null));

            Assert.True(result.IsFailure);
            Assert.Equal(WarrantyErrors.NotFound, result.Error);
        }

        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_malformed_length_is_refused_and_nothing_is_saved()
    {
        var world = new World();
        var mine = Mine();
        world.Warranties.Warranties.Add(mine);

        var result = await world.UpdateAsync(new UpdateWarranty(Caller, mine.Id, "Stol", 0, null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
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
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeWarrantyRepository Warranties { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<WarrantyView>> UpdateAsync(
            UpdateWarranty command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
