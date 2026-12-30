using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Insights;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Insights;

public class GetVatInsightsTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000f7");

    private static readonly DateTimeOffset Now = new(2026, 7, 14, 9, 41, 0, TimeSpan.Zero);

    private static readonly DateOnly JulyFirst = new(2026, 7, 1);
    private static readonly DateOnly JulyLast = new(2026, 7, 31);

    [Fact]
    public async Task The_moms_is_split_by_rate_largest_first()
    {
        var world = new World();

        var ica = ReceiptId.New();
        var espresso = ReceiptId.New();

        world.Lines =
        [
            new VatRateLineRow(ica, 25.00m, 18.56m),
            new VatRateLineRow(ica, 12.00m, 13.82m),
            new VatRateLineRow(espresso, 12.00m, 8.68m),
        ];

        var view = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Collection(
            view.Rates,
            slice =>
            {
                Assert.Equal(25.00m, slice.Rate);
                Assert.Equal(18.56m, slice.Amount);
                Assert.Equal(1, slice.ReceiptCount);
                Assert.Equal(1, slice.LineCount);
            },
            slice =>
            {
                Assert.Equal(12.00m, slice.Rate);
                Assert.Equal(22.50m, slice.Amount);
                Assert.Equal(2, slice.ReceiptCount);
                Assert.Equal(2, slice.LineCount);
            });

        Assert.Equal(41.06m, view.TotalVat);
    }

    [Fact]
    public async Task A_line_the_provider_read_without_a_rate_is_its_own_slice_and_sorts_last()
    {
        var world = new World();

        var receipt = ReceiptId.New();
        world.Lines =
        [
            new VatRateLineRow(receipt, null, 4.20m),
            new VatRateLineRow(receipt, 6.00m, 3.03m),
        ];

        var view = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal([6.00m, null], view.Rates.Select(slice => slice.Rate));
        Assert.Equal(7.23m, view.TotalVat);
    }

    [Fact]
    public async Task The_tip_total_is_the_sum_of_the_tips()
    {
        var world = new World();

        world.Receipts =
        [
            Receipt(JulyFirst, tax: 8.68m, tip: 4.00m),
            Receipt(JulyLast, tax: 12.00m, tip: 10.50m),
        ];

        Assert.Equal(14.50m, (await world.GetAsync(JulyFirst, JulyLast)).Value.TipTotal);
    }

    [Fact]
    public async Task A_receipt_with_a_vat_total_and_no_breakdown_is_counted_and_its_vat_is_unbroken()
    {
        var world = new World();

        var broken = ReceiptId.New();
        var unbroken = ReceiptId.New();

        world.Receipts =
        [
            Receipt(JulyFirst, tax: 18.56m, id: broken),
            Receipt(JulyLast, tax: 40.00m, id: unbroken),
        ];
        world.Lines = [new VatRateLineRow(broken, 25.00m, 18.56m)];

        var view = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(2, view.ReceiptsWithVat);
        Assert.Equal(1, view.ReceiptsWithBreakdown);
        Assert.Equal(1, view.ReceiptsWithVatButNoBreakdown);
        Assert.Equal(40.00m, view.UnbrokenTaxTotal);

        Assert.Equal(18.56m, view.TotalVat);
    }

    [Fact]
    public async Task The_business_only_flag_is_passed_through_to_both_reads()
    {
        var world = new World();

        await world.SendAsync(new GetVatInsights(Owner, JulyFirst, JulyLast, BusinessOnly: true));

        Assert.True(world.ReadModel.LastReceiptsRead!.Value.BusinessOnly);
        Assert.True(world.ReadModel.LastRateLinesRead!.Value.BusinessOnly);
        Assert.Equal(Owner, world.ReadModel.LastReceiptsRead.Value.UserId);
    }

    [Fact]
    public async Task A_request_that_names_no_period_gets_the_month_the_clock_is_in()
    {
        var world = new World();

        var view = (await world.SendAsync(
            new GetVatInsights(Owner, null, null, BusinessOnly: false))).Value;

        Assert.Equal(JulyFirst, view.From);
        Assert.Equal(JulyLast, view.To);
    }

    [Fact]
    public async Task Two_currencies_leave_the_code_unstated()
    {
        var world = new World();

        world.Receipts =
        [
            Receipt(JulyFirst, tax: 10.00m),
            Receipt(JulyLast, tax: 5.00m, currencyCode: "EUR"),
        ];

        Assert.Null((await world.GetAsync(JulyFirst, JulyLast)).Value.CurrencyCode);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(
            new GetVatInsights(Guid.Empty, JulyFirst, JulyLast, BusinessOnly: false));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_half_stated_period_is_refused_rather_than_completed(bool hasFrom, bool hasTo)
    {
        var world = new World();

        var result = await world.SendAsync(new GetVatInsights(
            Owner,
            hasFrom ? JulyFirst : null,
            hasTo ? JulyLast : null,
            BusinessOnly: false));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_ending_before_it_starts_is_refused()
    {
        var world = new World();

        var result = await world.GetAsync(JulyLast, JulyFirst);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_starting_on_the_first_day_of_the_calendar_is_answered()
    {
        var world = new World();

        var result = await world.GetAsync(DateOnly.MinValue, JulyLast);

        Assert.True(result.IsSuccess);
        Assert.Equal(DateOnly.MinValue, result.Value.From);
    }

    private static VatReceiptRow Receipt(
        DateOnly date,
        decimal? tax = null,
        decimal? tip = null,
        string? currencyCode = "SEK",
        ReceiptId? id = null) =>
        new(id ?? ReceiptId.New(), date, tax, tip, currencyCode, IsBusinessExpense: false);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IVatInsightsReadModel>(ReadModel);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeVatInsightsReadModel ReadModel { get; } = new();

        public IReadOnlyList<VatReceiptRow> Receipts
        {
            get => ReadModel.Receipts;
            set => ReadModel.Receipts = value;
        }

        public IReadOnlyList<VatRateLineRow> Lines
        {
            get => ReadModel.Lines;
            set => ReadModel.Lines = value;
        }

        public Task<Result<VatInsightsView>> GetAsync(
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken = default) =>
            SendAsync(new GetVatInsights(Owner, from, to, BusinessOnly: false), cancellationToken);

        public Task<Result<VatInsightsView>> SendAsync(
            GetVatInsights query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }

    private sealed class FakeVatInsightsReadModel : IVatInsightsReadModel
    {
        public IReadOnlyList<VatReceiptRow> Receipts { get; set; } = [];

        public IReadOnlyList<VatRateLineRow> Lines { get; set; } = [];

        public (Guid UserId, DateOnly From, DateOnly To, bool BusinessOnly)? LastReceiptsRead
        {
            get;
            private set;
        }

        public (Guid UserId, DateOnly From, DateOnly To, bool BusinessOnly)? LastRateLinesRead
        {
            get;
            private set;
        }

        public Task<IReadOnlyList<VatReceiptRow>> ReadReceiptsAsync(
            Guid userId,
            DateOnly from,
            DateOnly to,
            bool businessOnly,
            CancellationToken cancellationToken = default)
        {
            LastReceiptsRead = (userId, from, to, businessOnly);

            return Task.FromResult(Receipts);
        }

        public Task<IReadOnlyList<VatRateLineRow>> ReadRateLinesAsync(
            Guid userId,
            DateOnly from,
            DateOnly to,
            bool businessOnly,
            CancellationToken cancellationToken = default)
        {
            LastRateLinesRead = (userId, from, to, businessOnly);

            return Task.FromResult(Lines);
        }
    }
}
