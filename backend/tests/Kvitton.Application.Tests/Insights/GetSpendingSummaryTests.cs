using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Insights;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Insights;

public class GetSpendingSummaryTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000e1");

    private static readonly DateTimeOffset Now = new(2026, 7, 14, 9, 41, 0, TimeSpan.Zero);

    private static readonly DateOnly JulyFirst = new(2026, 7, 1);
    private static readonly DateOnly JulyLast = new(2026, 7, 31);

    [Fact]
    public async Task A_period_comes_back_with_its_total_its_count_and_the_receipts_it_is_made_of()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 100.00m),
            Row(new DateOnly(2026, 7, 9), 250.50m),
            Row(new DateOnly(2026, 7, 31), 49.50m),
        ];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(JulyFirst, summary.From);
        Assert.Equal(JulyLast, summary.To);
        Assert.Equal(400.00m, summary.TotalSpent);
        Assert.Equal(3, summary.ReceiptCount);
        Assert.Equal(0, summary.ReceiptsWithoutTotal);
        Assert.Equal("SEK", summary.CurrencyCode);
    }

    [Fact]
    public async Task The_last_day_of_the_period_is_inside_it_and_the_day_after_is_not()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(JulyLast, 10.00m),
            Row(JulyLast.AddDays(1), 99.00m),
        ];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(1, summary.ReceiptCount);
        Assert.Equal(10.00m, summary.TotalSpent);
    }

    [Fact]
    public async Task A_period_with_nothing_in_it_spends_zero_and_has_no_average_median_or_largest()
    {
        var world = new World();

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(decimal.Zero, summary.TotalSpent);
        Assert.Equal(0, summary.ReceiptCount);
        Assert.Null(summary.AverageReceipt);
        Assert.Null(summary.MedianReceipt);
        Assert.Null(summary.LargestReceipt);
        Assert.Null(summary.LargestReceiptId);
        Assert.Null(summary.CurrencyCode);
    }

    [Fact]
    public async Task The_average_is_the_total_over_the_receipts_that_carry_one_rounded_half_to_even()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            .. Enumerable.Range(0, 7).Select(day => Row(JulyFirst.AddDays(day), 0.50m)),
            Row(JulyFirst.AddDays(7), 1.50m),
        ];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(5.00m, summary.TotalSpent);
        Assert.Equal(0.62m, summary.AverageReceipt);
    }

    [Fact]
    public async Task The_median_of_an_odd_number_of_receipts_is_the_middle_one()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 1000.00m),
            Row(new DateOnly(2026, 7, 2), 20.00m),
            Row(new DateOnly(2026, 7, 3), 100.00m),
        ];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(100.00m, summary.MedianReceipt);
    }

    [Fact]
    public async Task The_median_of_an_even_number_of_receipts_is_the_mean_of_the_middle_two()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 10.00m),
            Row(new DateOnly(2026, 7, 2), 20.00m),
            Row(new DateOnly(2026, 7, 3), 31.00m),
            Row(new DateOnly(2026, 7, 4), 9000.00m),
        ];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(25.50m, summary.MedianReceipt);
        Assert.Equal(2265.25m, summary.AverageReceipt);
    }

    [Fact]
    public async Task The_largest_receipt_comes_back_with_the_id_that_earned_it()
    {
        var world = new World();

        var biggest = ReceiptId.New();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 100.00m),
            Row(new DateOnly(2026, 7, 2), 1299.00m, id: biggest),
            Row(new DateOnly(2026, 7, 3), 250.00m),
        ];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(1299.00m, summary.LargestReceipt);
        Assert.Equal(biggest, summary.LargestReceiptId);
    }

    [Fact]
    public async Task A_tie_for_the_largest_receipt_is_broken_by_id_so_the_answer_does_not_move()
    {
        var first = new ReceiptId(Guid.Parse("00000000-0000-4000-8000-000000000001"));
        var second = new ReceiptId(Guid.Parse("ffffffff-0000-4000-8000-000000000002"));

        var forwards = new World();
        forwards.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 500.00m, id: first),
            Row(new DateOnly(2026, 7, 2), 500.00m, id: second),
        ];

        var backwards = new World();
        backwards.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 500.00m, id: second),
            Row(new DateOnly(2026, 7, 1), 500.00m, id: first),
        ];

        Assert.Equal(first, (await forwards.GetAsync(JulyFirst, JulyLast)).Value.LargestReceiptId);
        Assert.Equal(first, (await backwards.GetAsync(JulyFirst, JulyLast)).Value.LargestReceiptId);
    }

    [Fact]
    public async Task A_receipt_with_no_total_is_counted_but_is_in_no_figure()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 100.00m),
            Row(new DateOnly(2026, 7, 2), 300.00m),
            Row(new DateOnly(2026, 7, 3), total: null),
        ];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(3, summary.ReceiptCount);
        Assert.Equal(1, summary.ReceiptsWithoutTotal);
        Assert.Equal(400.00m, summary.TotalSpent);
        Assert.Equal(200.00m, summary.AverageReceipt);
        Assert.Equal(200.00m, summary.MedianReceipt);
        Assert.Equal(300.00m, summary.LargestReceipt);
    }

    [Fact]
    public async Task A_period_whose_receipts_all_lack_a_total_spends_zero_and_says_why()
    {
        var world = new World();

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 3), total: null)];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(decimal.Zero, summary.TotalSpent);
        Assert.Equal(1, summary.ReceiptCount);
        Assert.Equal(1, summary.ReceiptsWithoutTotal);
        Assert.Null(summary.AverageReceipt);
    }

    [Fact]
    public async Task The_previous_period_is_summed_separately_and_the_change_is_a_percentage()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 9), 400.00m),
            Row(new DateOnly(2026, 6, 9), 200.00m),
            Row(new DateOnly(2026, 6, 20), 120.00m),
        ];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(400.00m, summary.TotalSpent);
        Assert.Equal(1, summary.ReceiptCount);
        Assert.Equal(new DateOnly(2026, 6, 1), summary.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 6, 30), summary.PreviousTo);
        Assert.Equal(320.00m, summary.PreviousTotalSpent);
        Assert.Equal(2, summary.PreviousReceiptCount);

        Assert.Equal(25.0m, summary.ChangePercentage);
    }

    [Fact]
    public async Task Spending_less_than_the_period_before_is_a_negative_percentage()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 9), 90.00m),
            Row(new DateOnly(2026, 6, 9), 100.00m),
        ];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(-10.0m, summary.ChangePercentage);
    }

    [Fact]
    public async Task A_previous_period_that_came_to_zero_has_no_percentage()
    {
        var world = new World();

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 9), 90.00m)];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal(decimal.Zero, summary.PreviousTotalSpent);
        Assert.Equal(0, summary.PreviousReceiptCount);
        Assert.Null(summary.ChangePercentage);
    }

    [Fact]
    public async Task A_request_that_names_no_period_gets_the_month_the_clock_is_in()
    {
        var world = new World();

        var summary = (await world.SendAsync(new GetSpendingSummary(Owner, null, null))).Value;

        Assert.Equal(JulyFirst, summary.From);
        Assert.Equal(JulyLast, summary.To);
        Assert.Equal(new DateOnly(2026, 6, 1), summary.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 6, 30), summary.PreviousTo);
    }

    [Fact]
    public async Task The_read_is_one_span_covering_both_periods_and_is_scoped_to_the_caller()
    {
        var world = new World();

        await world.GetAsync(JulyFirst, JulyLast);

        Assert.Equal(Owner, world.ReadModel.LastRead!.Value.UserId);
        Assert.Equal(new DateOnly(2026, 6, 1), world.ReadModel.LastRead.Value.From);
        Assert.Equal(JulyLast, world.ReadModel.LastRead.Value.To);
    }

    [Fact]
    public async Task Two_currencies_leave_the_code_unstated_rather_than_guessed()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 100.00m),
            Row(new DateOnly(2026, 7, 2), 50.00m, currencyCode: "EUR"),
        ];

        var summary = (await world.GetAsync(JulyFirst, JulyLast)).Value;

        Assert.Null(summary.CurrencyCode);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new GetSpendingSummary(Guid.Empty, JulyFirst, JulyLast));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_that_ends_before_it_starts_is_refused()
    {
        var world = new World();

        var result = await world.GetAsync(JulyLast, JulyFirst);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_half_stated_period_is_refused_rather_than_completed(bool hasFrom, bool hasTo)
    {
        var world = new World();

        var result = await world.SendAsync(new GetSpendingSummary(
            Owner,
            hasFrom ? JulyFirst : null,
            hasTo ? JulyLast : null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_starting_on_the_first_day_of_the_calendar_is_refused()
    {
        var world = new World();

        var result = await world.GetAsync(DateOnly.MinValue, JulyLast);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static SpendingReceiptRow Row(
        DateOnly date,
        decimal? total,
        ReceiptId? id = null,
        string? currencyCode = "SEK") =>
        new(id ?? ReceiptId.New(), date, total, total is null ? null : currencyCode, CategoryId: null, MerchantId: null);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<ISpendingInsightsReadModel>(ReadModel);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeSpendingInsightsReadModel ReadModel { get; } = new();

        public Task<Result<SpendingSummaryView>> GetAsync(
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken = default) =>
            SendAsync(new GetSpendingSummary(Owner, from, to), cancellationToken);

        public Task<Result<SpendingSummaryView>> SendAsync(
            GetSpendingSummary query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }

    private sealed class FakeSpendingInsightsReadModel : ISpendingInsightsReadModel
    {
        public IReadOnlyList<SpendingReceiptRow> Rows { get; set; } = [];

        public (Guid UserId, DateOnly From, DateOnly To)? LastRead { get; private set; }

        public Task<IReadOnlyList<SpendingReceiptRow>> ReadAsync(
            Guid userId,
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken = default)
        {
            LastRead = (userId, from, to);

            return Task.FromResult(Rows);
        }

        public Task<DateOnly?> ReadEarliestDateAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.Select(row => (DateOnly?)row.Date).Min());

        public Task<IReadOnlyList<MerchantFirstVisit>> ReadMerchantFirstVisitsAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MerchantFirstVisit>>([]);
    }
}
