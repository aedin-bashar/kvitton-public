using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Insights;

public class GetTopItemsTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000f1");

    private static readonly DateTimeOffset Now = new(2026, 7, 14, 9, 41, 0, TimeSpan.Zero);

    private static readonly DateOnly JulyFirst = new(2026, 7, 1);
    private static readonly DateOnly JulyLast = new(2026, 7, 31);

    [Fact]
    public async Task Each_item_comes_back_with_its_purchases_and_what_they_came_to()
    {
        var world = new World
        {
            Lines =
            [
                .. Enumerable
                    .Range(0, 24)
                    .Select(day => Line(
                        "ARLA MELLANMJÖLK 1,5L",
                        new DateOnly(2026, 7, 2).AddDays(day % 20),
                        unitPrice: 18.50m,
                        totalPrice: 18.42m)),
            ],
        };

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Items);

        Assert.Equal("arla mellanmjölk", slice.NormalisedName);
        Assert.Equal("ARLA MELLANMJÖLK 1,5L", slice.Label);
        Assert.Equal(24, slice.TimesBought);
        Assert.Equal(442.08m, slice.TotalSpent);
    }

    [Fact]
    public async Task Two_spellings_of_one_product_are_one_item()
    {
        var world = new World
        {
            Lines =
            [
                Line("ARLA MELLANMJÖLK 1,5L", new DateOnly(2026, 7, 2), totalPrice: 18.50m),
                Line("Arla Mellanmj 1.5 l", new DateOnly(2026, 7, 9), totalPrice: 18.90m),
            ],
        };

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Items);

        Assert.Equal(2, slice.TimesBought);

        Assert.Equal("Arla Mellanmj 1.5 l", slice.Label);
    }

    [Fact]
    public async Task The_items_come_back_most_bought_first()
    {
        var world = new World
        {
            Lines =
            [
                Line("MJÖLK", new DateOnly(2026, 7, 2), totalPrice: 18m),
                Line("MJÖLK", new DateOnly(2026, 7, 3), totalPrice: 18m),
                Line("MJÖLK", new DateOnly(2026, 7, 4), totalPrice: 18m),
                Line("KAFFE", new DateOnly(2026, 7, 5), totalPrice: 79m),
                Line("KAFFE", new DateOnly(2026, 7, 6), totalPrice: 79m),
                Line("DISKMASKIN", new DateOnly(2026, 7, 7), totalPrice: 6990m),
            ],
        };

        var items = (await world.GetAsync(JulyFirst, JulyLast)).Value.Items;

        Assert.Equal(["mjölk", "kaffe", "diskmaskin"], items.Select(item => item.NormalisedName));
    }

    [Fact]
    public async Task An_item_that_only_the_spend_ranking_keeps_is_returned_too()
    {
        var world = new World
        {
            Lines =
            [
                .. Enumerable
                    .Range(0, 6)
                    .Select(day => Line("MJÖLK", new DateOnly(2026, 7, 2).AddDays(day), totalPrice: 18m)),
                Line("DISKMASKIN", new DateOnly(2026, 7, 20), totalPrice: 6990m),
            ],
        };

        var items = (await world.GetAsync(JulyFirst, JulyLast, top: 1)).Value.Items;

        Assert.Equal(2, items.Count);
        Assert.Equal("mjölk", items[0].NormalisedName);
        Assert.Equal("diskmaskin", items[1].NormalisedName);
        Assert.Equal(6990m, items[1].TotalSpent);
    }

    [Fact]
    public async Task An_item_in_both_rankings_appears_once()
    {
        var world = new World
        {
            Lines =
            [
                Line("MJÖLK", new DateOnly(2026, 7, 2), totalPrice: 18m),
                Line("MJÖLK", new DateOnly(2026, 7, 3), totalPrice: 18m),
            ],
        };

        Assert.Single((await world.GetAsync(JulyFirst, JulyLast, top: 5)).Value.Items);
    }

    [Fact]
    public async Task The_list_is_capped_and_the_count_says_what_was_left_out()
    {
        var world = new World
        {
            Lines =
            [
                .. Enumerable
                    .Range(0, 8)
                    .Select(n => Line($"VARA {n}", new DateOnly(2026, 7, 2), totalPrice: 10m + n)),
            ],
        };

        var view = (await world.GetAsync(JulyFirst, JulyLast, top: 2)).Value;

        Assert.True(view.Items.Count <= 4);
        Assert.Equal(8, view.ItemCount);
    }

    [Fact]
    public async Task The_price_move_is_measured_between_the_first_and_last_priced_day()
    {
        var world = new World
        {
            Lines =
            [
                Line("MJÖLK", new DateOnly(2026, 7, 2), unitPrice: 16.60m, totalPrice: 16.60m),
                Line("MJÖLK", new DateOnly(2026, 7, 14), unitPrice: 17.90m, totalPrice: 17.90m),
                Line("MJÖLK", new DateOnly(2026, 7, 28), unitPrice: 18.90m, totalPrice: 18.90m),
            ],
        };

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Items);

        Assert.Equal(16.60m, slice.FirstUnitPrice);
        Assert.Equal(18.90m, slice.LatestUnitPrice);
        Assert.Equal(13.9m, slice.PriceChangePercent);
    }

    [Fact]
    public async Task Two_purchases_on_one_day_are_one_reading_and_so_state_no_change()
    {
        var world = new World
        {
            Lines =
            [
                Line("MJÖLK", new DateOnly(2026, 7, 2), unitPrice: 16.60m, totalPrice: 16.60m),
                Line("MJÖLK", new DateOnly(2026, 7, 2), unitPrice: 18.90m, totalPrice: 18.90m),
            ],
        };

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Items);

        Assert.Equal(2, slice.TimesBought);

        Assert.Equal(16.60m, slice.FirstUnitPrice);
        Assert.Equal(16.60m, slice.LatestUnitPrice);
        Assert.Null(slice.PriceChangePercent);
    }

    [Fact]
    public async Task An_item_bought_once_states_no_price_change()
    {
        var world = new World
        {
            Lines = [Line("MJÖLK", new DateOnly(2026, 7, 2), unitPrice: 18.90m, totalPrice: 18.90m)],
        };

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Items);

        Assert.Equal(18.90m, slice.FirstUnitPrice);
        Assert.Equal(18.90m, slice.LatestUnitPrice);
        Assert.Null(slice.PriceChangePercent);
    }

    [Fact]
    public async Task A_unit_price_is_derived_from_the_quantity_and_the_line_total()
    {
        var world = new World
        {
            Lines =
            [
                Line("BANAN KRAV", new DateOnly(2026, 7, 2), quantity: 1.24m, totalPrice: 34.60m),
            ],
        };

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Items);

        Assert.Equal(27.90m, slice.LatestUnitPrice);
    }

    [Fact]
    public async Task A_line_with_no_unit_price_and_no_quantity_is_on_no_chart()
    {
        var world = new World
        {
            Lines = [Line("VARA", new DateOnly(2026, 7, 2), totalPrice: 46.00m)],
        };

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Items);

        Assert.Equal(1, slice.TimesBought);
        Assert.Equal(46.00m, slice.TotalSpent);
        Assert.Null(slice.FirstUnitPrice);
        Assert.Null(slice.LatestUnitPrice);
    }

    [Fact]
    public async Task The_quantity_is_not_multiplied_into_the_purchase_count()
    {
        var world = new World
        {
            Lines =
            [
                Line("MJÖLK", new DateOnly(2026, 7, 2), quantity: 2m, unitPrice: 18.50m, totalPrice: 37.00m),
            ],
        };

        var slice = Assert.Single((await world.GetAsync(JulyFirst, JulyLast)).Value.Items);

        Assert.Equal(1, slice.TimesBought);
        Assert.Equal(37.00m, slice.TotalSpent);
    }

    [Fact]
    public async Task A_line_with_no_total_is_a_purchase_that_added_nothing()
    {
        var world = new World
        {
            Lines =
            [
                Line("MJÖLK", new DateOnly(2026, 7, 2), totalPrice: 18.50m),
                Line("MJÖLK", new DateOnly(2026, 7, 3)),
            ],
        };

        var view = (await world.GetAsync(JulyFirst, JulyLast)).Value;
        var slice = Assert.Single(view.Items);

        Assert.Equal(2, slice.TimesBought);
        Assert.Equal(18.50m, slice.TotalSpent);
        Assert.Equal(1, view.LinesWithoutTotal);
    }

    [Fact]
    public async Task A_line_with_no_grouping_key_is_in_no_item_and_is_counted()
    {
        var world = new World
        {
            Lines =
            [
                Line("MJÖLK", new DateOnly(2026, 7, 2), totalPrice: 18.50m),
                Line("KAFFE", new DateOnly(2026, 7, 3), totalPrice: 79.00m) with { NormalisedName = null },
            ],
        };

        var view = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal("mjölk", Assert.Single(view.Items).NormalisedName);
        Assert.Equal(1, view.LinesWithoutKey);
        Assert.Equal(2, view.LinesCounted);
    }

    [Fact]
    public async Task The_basket_figures_are_over_every_line_and_over_the_receipts_that_carry_one()
    {
        var first = ReceiptId.New();
        var second = ReceiptId.New();

        var world = new World
        {
            Lines =
            [
                Line("MJÖLK", new DateOnly(2026, 7, 2), totalPrice: 18.00m, receipt: first),
                Line("KAFFE", new DateOnly(2026, 7, 2), totalPrice: 79.00m, receipt: first),
                Line("ÄGG", new DateOnly(2026, 7, 2), totalPrice: 44.00m, receipt: first),
                Line("MJÖLK", new DateOnly(2026, 7, 9), totalPrice: 18.00m, receipt: second),
            ],
        };

        var view = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(2, view.ReceiptsWithItems);
        Assert.Equal(2.00m, view.AverageItemsPerReceipt);
        Assert.Equal(39.75m, view.AverageItemPrice);
    }

    [Fact]
    public async Task The_basket_figures_count_lines_with_no_grouping_key_too()
    {
        var receipt = ReceiptId.New();

        var world = new World
        {
            Lines =
            [
                Line("MJÖLK", new DateOnly(2026, 7, 2), totalPrice: 18.00m, receipt: receipt),
                Line("KAFFE", new DateOnly(2026, 7, 2), totalPrice: 80.00m, receipt: receipt)
                    with { NormalisedName = null },
            ],
        };

        var view = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(2.00m, view.AverageItemsPerReceipt);
        Assert.Equal(49.00m, view.AverageItemPrice);
    }

    [Fact]
    public async Task A_period_with_nothing_in_it_has_no_items_and_no_basket()
    {
        var view = (await new World().GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Empty(view.Items);
        Assert.Equal(0, view.ItemCount);
        Assert.Null(view.AverageItemsPerReceipt);
        Assert.Null(view.AverageItemPrice);
    }

    [Fact]
    public async Task A_request_with_no_period_reads_the_month_the_clock_is_in()
    {
        var world = new World();

        var view = (await world.SendAsync(
            new GetTopItems(Owner, null, null, GetTopItems.DefaultTop))).Value;

        Assert.Equal(JulyFirst, view.From);
        Assert.Equal(JulyLast, view.To);
        Assert.Equal((Owner, JulyFirst, JulyLast), world.ReadModel.LastRead);
    }

    [Fact]
    public async Task The_read_is_scoped_to_the_caller_and_to_the_period()
    {
        var world = new World();

        await world.GetAsync(JulyFirst, JulyLast);

        Assert.Equal((Owner, JulyFirst, JulyLast), world.ReadModel.LastRead);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_half_stated_period_is_refused_rather_than_completed(bool hasFrom, bool hasTo)
    {
        var result = await new World().SendAsync(new GetTopItems(
            Owner,
            hasFrom ? JulyFirst : null,
            hasTo ? JulyLast : null,
            GetTopItems.DefaultTop));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_that_ends_before_it_starts_is_refused()
    {
        var result = await new World().GetAsync(JulyLast, JulyFirst);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(GetTopItems.MaximumTop + 1)]
    public async Task A_top_outside_the_range_is_refused(int top)
    {
        var result = await new World().GetAsync(JulyFirst, JulyLast, top);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_starting_on_the_first_day_of_the_calendar_is_answered()
    {
        var result = await new World().GetAsync(DateOnly.MinValue, JulyLast);

        Assert.True(result.IsSuccess);
        Assert.Equal(DateOnly.MinValue, result.Value.From);
    }

    private static ItemLineRow Line(
        string description,
        DateOnly date,
        decimal? quantity = null,
        decimal? unitPrice = null,
        decimal? totalPrice = null,
        ReceiptId? receipt = null) =>
        new(
            receipt ?? ReceiptId.New(),
            NormalisedItemName.TryFrom(description, out var key) ? key.Value : null,
            description,
            date,
            quantity,
            unitPrice,
            totalPrice,
            totalPrice is null && unitPrice is null ? null : "SEK");

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IItemInsightsReadModel>(ReadModel);
            services.AddSingleton<IMerchantRepository>(new FakeMerchantRepository());
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeItemInsightsReadModel ReadModel { get; } = new();

        public IReadOnlyList<ItemLineRow> Lines
        {
            get => ReadModel.Lines;
            init => ReadModel.Lines = value;
        }

        public Task<Result<ItemBreakdownView>> GetAsync(
            DateOnly from,
            DateOnly to,
            int top = GetTopItems.DefaultTop,
            CancellationToken cancellationToken = default) =>
            SendAsync(new GetTopItems(Owner, from, to, top), cancellationToken);

        public Task<Result<ItemBreakdownView>> SendAsync(
            GetTopItems query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }

    private sealed class FakeItemInsightsReadModel : IItemInsightsReadModel
    {
        public IReadOnlyList<ItemLineRow> Lines { get; set; } = [];

        public (Guid UserId, DateOnly From, DateOnly To)? LastRead { get; private set; }

        public Task<IReadOnlyList<ItemLineRow>> ReadAsync(
            Guid userId,
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken = default)
        {
            LastRead = (userId, from, to);

            return Task.FromResult(Lines);
        }

        public Task<IReadOnlyList<ItemPriceRow>> ReadPriceHistoryAsync(
            Guid userId,
            string normalisedName,
            MerchantId? merchantId,
            CancellationToken cancellationToken = default,
        DateOnly? from = null, DateOnly? to = null) =>
            Task.FromResult<IReadOnlyList<ItemPriceRow>>([]);
    }
}
