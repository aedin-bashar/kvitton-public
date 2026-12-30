using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Merchants;

public class GetMerchantSpendingTests
{
    private static readonly Guid Owner = Guid.Parse("6f1f3c1e-0000-4000-8000-0000000000c1");

    private static readonly MerchantId Shop = new(Guid.Parse("6f1f3c1e-0000-4000-8000-0000000000c2"));

    [Fact]
    public async Task A_merchant_the_caller_has_shopped_at_comes_back_with_the_directory_row_and_the_totals()
    {
        var world = new World();

        world.ReadModel.Snapshots[Shop.Value] = new MerchantSpendingSnapshot(
            "ICA Maxi Lindhagen",
            "Lindhagensgatan 76",
            "112 18",
            "Stockholm",
            "SE",
            "SEK",
            TotalSpent: 1284.00m,
            Visits: 7,
            FirstVisit: new DateOnly(2026, 1, 8),
            LastVisit: new DateOnly(2026, 7, 27),
            UsualItems:
            [
                new MerchantUsualItem("Arla Mellanmjölk 1,5 l", 19, 18.90m),
                new MerchantUsualItem("Ägg Frigående 12-p", 14, 44.90m),
            ]);

        var page = (await world.GetAsync(Shop)).Value;

        Assert.Equal(Shop.Value, page.MerchantId);
        Assert.Equal("ICA Maxi Lindhagen", page.Name);
        Assert.Equal("Lindhagensgatan 76", page.Address);
        Assert.Equal("112 18", page.PostalCode);
        Assert.Equal("Stockholm", page.City);
        Assert.Equal("SE", page.CountryCode);
        Assert.Equal("SEK", page.CurrencyCode);
        Assert.Equal(1284.00m, page.TotalSpent);
        Assert.Equal(7, page.Visits);
        Assert.Equal(new DateOnly(2026, 1, 8), page.FirstVisit);
        Assert.Equal(new DateOnly(2026, 7, 27), page.LastVisit);
        Assert.Equal(2, page.UsualItems.Count);
        Assert.Equal("Arla Mellanmjölk 1,5 l", page.UsualItems[0].Description);
        Assert.Equal(19, page.UsualItems[0].TimesBought);
        Assert.Equal(18.90m, page.UsualItems[0].LastPrice);
    }

    [Fact]
    public async Task The_average_basket_is_the_total_divided_by_the_visits()
    {
        var world = new World();

        world.ReadModel.Snapshots[Shop.Value] = Snapshot(totalSpent: 1284.00m, visits: 7);

        var page = (await world.GetAsync(Shop)).Value;

        Assert.Equal(183.43m, page.AverageBasket);
    }

    [Fact]
    public async Task The_average_rounds_half_to_even_like_every_other_money_figure()
    {
        var world = new World();

        world.ReadModel.Snapshots[Shop.Value] = Snapshot(totalSpent: 5.00m, visits: 8);

        var page = (await world.GetAsync(Shop)).Value;

        Assert.Equal(0.62m, page.AverageBasket);
    }

    [Fact]
    public async Task A_merchant_with_no_snapshot_is_not_found()
    {
        var world = new World();

        var result = await world.GetAsync(Shop);

        Assert.True(result.IsFailure);
        Assert.Equal(MerchantErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task The_read_is_scoped_to_the_caller_and_carries_the_page_size_cap()
    {
        var world = new World();

        world.ReadModel.Snapshots[Shop.Value] = Snapshot();

        await world.GetAsync(Shop);

        Assert.Equal(Owner, world.ReadModel.LastRead!.Value.UserId);
        Assert.Equal(Shop, world.ReadModel.LastRead.Value.MerchantId);
        Assert.Equal(GetMerchantSpending.UsualItemCount, world.ReadModel.LastRead.Value.UsualItemLimit);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new GetMerchantSpending(Guid.Empty, Shop));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static MerchantSpendingSnapshot Snapshot(
        decimal totalSpent = 100m,
        int visits = 1) =>
        new(
            "ICA Maxi Lindhagen",
            Address: null,
            PostalCode: null,
            City: null,
            CountryCode: null,
            CurrencyCode: "SEK",
            totalSpent,
            visits,
            FirstVisit: null,
            LastVisit: null,
            UsualItems: []);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IMerchantInsightsReadModel>(ReadModel);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeMerchantInsightsReadModel ReadModel { get; } = new();

        public Task<Result<MerchantSpendingView>> GetAsync(
            MerchantId merchantId,
            CancellationToken cancellationToken = default) =>
            SendAsync(new GetMerchantSpending(Owner, merchantId), cancellationToken);

        public Task<Result<MerchantSpendingView>> SendAsync(
            GetMerchantSpending query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }

    private sealed class FakeMerchantInsightsReadModel : IMerchantInsightsReadModel
    {
        public Dictionary<Guid, MerchantSpendingSnapshot> Snapshots { get; } = [];

        public (Guid UserId, MerchantId MerchantId, int UsualItemLimit)? LastRead { get; private set; }

        public Task<MerchantSpendingSnapshot?> FindAsync(
            Guid userId,
            MerchantId merchantId,
            int usualItemLimit,
            CancellationToken cancellationToken = default,
        DateOnly? from = null, DateOnly? to = null)
        {
            LastRead = (userId, merchantId, usualItemLimit);

            return Task.FromResult(
                Snapshots.TryGetValue(merchantId.Value, out var snapshot) ? snapshot : null);
        }
    }
}
