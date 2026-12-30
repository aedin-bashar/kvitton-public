using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Merchants;
using Kvitton.Application.Search;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Search;

public class SearchReceiptsTests
{
    private static readonly Guid Owner = Guid.Parse("5c1d9f00-0000-4000-8000-00000000a7b2");

    [Fact]
    public async Task Merchant_rows_fold_to_one_hit_per_shop_with_its_visits_spend_and_last_date()
    {
        var world = new World();
        var ica = world.Shop("ICA Maxi Lindhagen", "Stockholm");

        world.ReadModel.Merchants =
        [
            Merchant(ica, "ICA Maxi Lindhagen", "Stockholm", 200m, new DateOnly(2026, 5, 2)),
            Merchant(ica, "ICA Maxi Lindhagen", "Stockholm", 284m, new DateOnly(2026, 7, 20)),
        ];

        var hit = Assert.Single((await world.SearchAsync("maxi")).Value.Merchants);

        Assert.Equal(ica.Value, hit.MerchantId);
        Assert.Equal("ICA Maxi Lindhagen", hit.Name);
        Assert.Equal("Stockholm", hit.City);
        Assert.Equal(2, hit.Visits);
        Assert.Equal(484m, hit.TotalSpent);
        Assert.Equal("SEK", hit.CurrencyCode);
        Assert.Equal(new DateOnly(2026, 7, 20), hit.LastVisit);
    }

    [Fact]
    public async Task The_merchant_hits_come_back_most_visited_first()
    {
        var world = new World();
        var often = world.Shop("ICA Nära", "Stockholm");
        var seldom = world.Shop("ICA Maxi", "Solna");

        world.ReadModel.Merchants =
        [
            Merchant(seldom, "ICA Maxi", "Solna", 900m, new DateOnly(2026, 7, 1)),
            Merchant(often, "ICA Nära", "Stockholm", 50m, new DateOnly(2026, 7, 2)),
            Merchant(often, "ICA Nära", "Stockholm", 60m, new DateOnly(2026, 7, 3)),
        ];

        var hits = (await world.SearchAsync("ica")).Value.Merchants;

        Assert.Equal([often.Value, seldom.Value], hits.Select(hit => hit.MerchantId));
    }

    [Fact]
    public async Task A_numeric_term_becomes_a_whole_krona_window_and_a_fractional_one_an_ore()
    {
        var world = new World();

        await world.SearchAsync("742");
        Assert.Equal((742m, 743m), world.ReadModel.LastWindow);

        await world.SearchAsync("742,50");
        Assert.Equal((742.50m, 742.51m), world.ReadModel.LastWindow);
    }

    [Fact]
    public async Task A_term_that_is_not_a_number_runs_no_money_search()
    {
        var world = new World();
        world.ReadModel.Receipts = [Receipt(null, new DateOnly(2026, 7, 1), 999m)];

        var results = await world.SearchAsync("batterier");

        Assert.Null(world.ReadModel.LastWindow);
        Assert.Empty(results.Value.Receipts);
    }

    [Fact]
    public async Task Item_and_receipt_hits_get_their_shop_name_from_the_directory_in_one_read()
    {
        var world = new World();
        var clas = world.Shop("Clas Ohlson", "Insjön");

        world.ReadModel.Items =
        [
            Item(clas, ReceiptId.New(), "Batterier AA 4-pack", new DateOnly(2026, 6, 12), 1m, 89m, 89m),
        ];
        world.ReadModel.Receipts = [Receipt(clas, new DateOnly(2026, 6, 12), 742m)];

        var results = await world.SearchAsync("742");

        Assert.Equal("Clas Ohlson", Assert.Single(results.Value.Items).MerchantName);
        Assert.Equal("Clas Ohlson", Assert.Single(results.Value.Receipts).MerchantName);
        Assert.Equal(89m, Assert.Single(results.Value.Items).UnitPrice);

        Assert.Single(world.Merchants.ListedIds);
    }

    [Fact]
    public async Task A_line_with_only_a_total_and_a_quantity_gets_a_derived_unit_price()
    {
        var world = new World();

        world.ReadModel.Items =
        [
            Item(null, ReceiptId.New(), "Banan", new DateOnly(2026, 6, 12), 1.24m, null, 34.60m),
        ];

        Assert.Equal(27.90m, Assert.Single((await world.SearchAsync("banan")).Value.Items).UnitPrice);
    }

    [Fact]
    public async Task The_more_flags_fire_when_a_group_hits_its_cap()
    {
        var world = new World();
        var cap = SearchReceipts.MaxResultsPerGroup;

        world.ReadModel.Items =
        [
            .. Enumerable.Range(0, cap + 1).Select(i =>
                Item(null, ReceiptId.New(), $"Vara {i}", new DateOnly(2026, 6, 12), 1m, 5m, 5m)),
        ];

        var results = await world.SearchAsync("vara");

        Assert.Equal(cap, results.Value.Items.Count);
        Assert.True(results.Value.MoreItems);
        Assert.False(results.Value.MoreMerchants);
    }

    [Fact]
    public async Task The_term_is_trimmed_before_it_is_searched_and_echoed()
    {
        var world = new World();

        var results = await world.SearchAsync("  ica  ");

        Assert.Equal("ica", results.Value.Query);
        Assert.Equal("ica", world.ReadModel.LastMerchantTerm);
    }

    [Fact]
    public async Task The_read_is_scoped_to_the_caller()
    {
        var world = new World();

        await world.SearchAsync("ica");

        Assert.Equal(Owner, world.ReadModel.LastUser);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a")]
    public async Task A_query_that_is_blank_or_too_short_is_refused(string query)
    {
        var world = new World();

        var result = await world.SearchAsync(query);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_query_longer_than_the_bound_is_refused()
    {
        var world = new World();

        var result = await world.SearchAsync(new string('x', SearchReceipts.MaxQueryLength + 1));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static MerchantSearchRow Merchant(
        MerchantId id,
        string name,
        string? city,
        decimal total,
        DateOnly date) =>
        new(id, name, city, date, total, "SEK");

    private static ItemSearchRow Item(
        MerchantId? merchant,
        ReceiptId receipt,
        string description,
        DateOnly date,
        decimal? quantity,
        decimal? unitPrice,
        decimal? totalPrice) =>
        new(receipt, merchant, description, date, quantity, unitPrice, totalPrice, "SEK");

    private static ReceiptSearchRow Receipt(MerchantId? merchant, DateOnly date, decimal total) =>
        new(ReceiptId.New(), merchant, ReceiptStatus.Confirmed, date, total, "SEK");

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<ISearchReadModel>(ReadModel);
            services.AddSingleton<IMerchantRepository>(Merchants);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeSearchReadModel ReadModel { get; } = new();

        public FakeMerchantRepository Merchants { get; } = new();

        public MerchantId Shop(string name, string city)
        {
            var merchant = Merchants.Existing(name, DateTimeOffset.UnixEpoch);
            merchant.DescribeAddress(address: null, postalCode: null, city, CountryCode.From("SE"));

            return merchant.Id;
        }

        public Task<Result<SearchResults>> SearchAsync(string query) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new SearchReceipts(Owner, query));
    }

    private sealed class FakeSearchReadModel : ISearchReadModel
    {
        public IReadOnlyList<MerchantSearchRow> Merchants { get; set; } = [];

        public IReadOnlyList<ItemSearchRow> Items { get; set; } = [];

        public IReadOnlyList<ReceiptSearchRow> Receipts { get; set; } = [];

        public Guid? LastUser { get; private set; }

        public string? LastMerchantTerm { get; private set; }

        public (decimal Min, decimal Max)? LastWindow { get; private set; }

        public Task<IReadOnlyList<MerchantSearchRow>> SearchMerchantsAsync(
            Guid userId,
            string term,
            CancellationToken cancellationToken = default)
        {
            LastUser = userId;
            LastMerchantTerm = term;

            return Task.FromResult(Merchants);
        }

        public Task<IReadOnlyList<ItemSearchRow>> SearchItemsAsync(
            Guid userId,
            string term,
            int limit,
            CancellationToken cancellationToken = default)
        {
            LastUser = userId;

            return Task.FromResult<IReadOnlyList<ItemSearchRow>>([.. Items.Take(limit)]);
        }

        public Task<IReadOnlyList<ReceiptSearchRow>> SearchReceiptsByTotalAsync(
            Guid userId,
            decimal minInclusive,
            decimal maxExclusive,
            int limit,
            CancellationToken cancellationToken = default)
        {
            LastUser = userId;
            LastWindow = (minInclusive, maxExclusive);

            return Task.FromResult<IReadOnlyList<ReceiptSearchRow>>([.. Receipts.Take(limit)]);
        }
    }
}
