using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Warranties;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Warranties;

public class ListWarrantiesTests
{
    private static readonly Guid Caller = Guid.Parse("a1a1a1a1-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2027, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static WarrantyTracking For(Guid user, DateOnly bought, int months, string name) =>
        WarrantyTracking.Create(
            WarrantyTrackingId.New(), user, ReceiptId.New(), null, name, months, bought, null);

    [Fact]
    public async Task Only_the_callers_warranties_come_back_soonest_to_expire_first()
    {
        var world = new World();

        var later = For(Caller, new DateOnly(2026, 1, 1), 36, "Cykel");
        var sooner = For(Caller, new DateOnly(2026, 1, 1), 24, "Dammsugare");
        world.Warranties.Warranties.Add(later);
        world.Warranties.Warranties.Add(sooner);
        world.Warranties.Warranties.Add(For(Guid.NewGuid(), new DateOnly(2026, 1, 1), 12, "Annans"));

        var result = await world.ListAsync(new ListWarranties(Caller));

        Assert.True(result.IsSuccess);
        Assert.Equal(
            new[] { "Dammsugare", "Cykel" },
            result.Value.Select(w => w.ProductName).ToArray());
    }

    [Fact]
    public async Task The_derived_fields_are_measured_against_the_clock()
    {
        var world = new World();

        world.Warranties.Warranties.Add(For(Caller, new DateOnly(2025, 5, 1), 24, "Telefon"));

        var result = await world.ListAsync(new ListWarranties(Caller));

        var row = Assert.Single(result.Value);
        Assert.True(row.HasExpired);
        Assert.Equal(new DateOnly(2027, 5, 1).DayNumber - new DateOnly(2027, 6, 1).DayNumber, row.DaysUntilExpiry);
    }

    [Fact]
    public async Task An_account_with_no_warranties_gets_an_empty_list()
    {
        var world = new World();

        var result = await world.ListAsync(new ListWarranties(Caller));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IWarrantyRepository>(Warranties);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeWarrantyRepository Warranties { get; } = new();

        public Task<Result<IReadOnlyList<WarrantyView>>> ListAsync(
            ListWarranties query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }
}
