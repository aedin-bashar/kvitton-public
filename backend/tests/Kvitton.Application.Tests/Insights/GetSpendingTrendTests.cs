using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Insights;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Insights;

public class GetSpendingTrendTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000e2");

    private static readonly DateTimeOffset Now = new(2026, 7, 14, 9, 41, 0, TimeSpan.Zero);

    private static readonly DateOnly LongHistory = new(2020, 1, 1);

    [Fact]
    public async Task Range_clips_partial_months_and_preserves_empty_months()
    {
        var world = new World();
        var from = new DateOnly(2023, 1, 21);
        var to = new DateOnly(2023, 3, 2);
        world.ReadModel.Rows = [Row(from, 10m), Row(to, 20m)];
        var trend = (await world.SendAsync(new GetSpendingTrend(Owner, TrendGranularity.Month, 12, to, from))).Value;
        Assert.Equal(from, trend.Points[0].From);
        Assert.Equal(to, trend.Points[^1].To);
        Assert.Equal(new decimal[] { 10m, 0m, 20m }, trend.Points.Select(point => point.TotalSpent));
        Assert.Equal(from, world.ReadModel.LastRead!.Value.From);
        Assert.Equal(to, world.ReadModel.LastRead.Value.To);
    }

    [Fact]
    public async Task A_monthly_trend_is_twelve_buckets_ending_with_the_month_the_clock_is_in()
    {
        var world = new World();

        var trend = (await world.GetAsync()).Value;

        Assert.Equal(TrendGranularity.Month, trend.Granularity);
        Assert.Equal(12, trend.Points.Count);

        Assert.Equal("2025-08", trend.Points[0].Key);
        Assert.Equal("2026-07", trend.Points[^1].Key);

        Assert.Equal(new DateOnly(2025, 8, 1), trend.From);
        Assert.Equal(new DateOnly(2026, 7, 31), trend.To);
    }

    [Fact]
    public async Task An_explicit_month_anchors_the_chart_in_history_instead_of_now()
    {
        var world = new World();
        var trend = (await world.SendAsync(new GetSpendingTrend(
            Owner, TrendGranularity.Month, 12, new DateOnly(2024, 2, 29)))).Value;

        Assert.Equal("2024-02", trend.Points[^1].Key);
        Assert.Equal(new DateOnly(2024, 2, 29), trend.To);
        Assert.Equal(new DateOnly(2024, 2, 29), world.ReadModel.LastRead!.Value.To);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9999)]
    public async Task Unsafe_trend_anchors_are_validation_errors(int year)
    {
        var result = await new World().SendAsync(new GetSpendingTrend(
            Owner, TrendGranularity.Month, 12, new DateOnly(year, 1, 1)));
        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task Each_bucket_carries_what_was_spent_in_it()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 100.00m),
            Row(new DateOnly(2026, 7, 31), 50.00m),
            Row(new DateOnly(2026, 6, 30), 900.00m),
        ];

        var trend = (await world.GetAsync()).Value;

        Assert.Equal(150.00m, Point(trend, "2026-07").TotalSpent);
        Assert.Equal(2, Point(trend, "2026-07").ReceiptCount);
        Assert.Equal(900.00m, Point(trend, "2026-06").TotalSpent);
        Assert.Equal("SEK", trend.CurrencyCode);
    }

    [Fact]
    public async Task A_month_with_nothing_in_it_is_a_zero_and_not_a_missing_point()
    {
        var world = new World();

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 2), 100.00m)];

        var trend = (await world.GetAsync()).Value;

        Assert.Equal(12, trend.Points.Count);
        Assert.All(trend.Points.SkipLast(1), point => Assert.Equal(decimal.Zero, point.TotalSpent));
        Assert.All(trend.Points.SkipLast(1), point => Assert.Equal(0, point.ReceiptCount));
        Assert.Equal(100.00m, trend.Points[^1].TotalSpent);
    }

    [Fact]
    public async Task A_receipt_with_no_total_is_counted_in_its_bucket_and_adds_nothing()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 100.00m),
            Row(new DateOnly(2026, 7, 3), total: null),
        ];

        var july = Point((await world.GetAsync()).Value, "2026-07");

        Assert.Equal(100.00m, july.TotalSpent);
        Assert.Equal(2, july.ReceiptCount);
        Assert.Equal(1, july.ReceiptsWithoutTotal);
    }

    [Fact]
    public async Task A_monthly_trend_reads_eleven_months_further_back_than_it_draws()
    {
        var world = new World();

        await world.GetAsync();

        Assert.Equal(Owner, world.ReadModel.LastRead!.Value.UserId);
        Assert.Equal(new DateOnly(2024, 9, 1), world.ReadModel.LastRead.Value.From);
        Assert.Equal(new DateOnly(2026, 7, 31), world.ReadModel.LastRead.Value.To);
    }

    [Fact]
    public async Task The_rolling_three_month_average_is_this_month_and_the_two_before_it()
    {
        var world = new World { Earliest = LongHistory };

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 5, 10), 300.00m),
            Row(new DateOnly(2026, 6, 10), 600.00m),
            Row(new DateOnly(2026, 7, 10), 900.00m),
        ];

        var trend = (await world.GetAsync()).Value;

        Assert.Equal(600.00m, Point(trend, "2026-07").RollingThreeMonthAverage);

        Assert.Equal(300.00m, Point(trend, "2026-06").RollingThreeMonthAverage);

        Assert.Equal(150.00m, Point(trend, "2026-07").RollingTwelveMonthAverage);
    }

    [Fact]
    public async Task The_first_bar_averages_months_that_are_behind_the_chart()
    {
        var world = new World { Earliest = LongHistory };

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2025, 7, 5), 120.00m),
            Row(new DateOnly(2025, 8, 5), 240.00m),
        ];

        var first = Point((await world.GetAsync()).Value, "2025-08");

        Assert.Equal(120.00m, first.RollingThreeMonthAverage);
        Assert.Equal(30.00m, first.RollingTwelveMonthAverage);
    }

    [Fact]
    public async Task A_rolling_window_reaching_back_past_the_first_receipt_is_not_stated()
    {
        var world = new World { Earliest = new DateOnly(2026, 6, 3) };

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 6, 3), 600.00m),
            Row(new DateOnly(2026, 7, 10), 900.00m),
        ];

        var trend = (await world.GetAsync()).Value;

        Assert.Null(Point(trend, "2026-07").RollingThreeMonthAverage);
        Assert.All(trend.Points, point => Assert.Null(point.RollingTwelveMonthAverage));
    }

    [Fact]
    public async Task A_rolling_window_opening_in_the_month_of_the_first_receipt_is_stated()
    {
        var world = new World { Earliest = new DateOnly(2026, 5, 29) };

        world.ReadModel.Rows = [Row(new DateOnly(2026, 5, 29), 300.00m)];

        var trend = (await world.GetAsync()).Value;

        Assert.Equal(100.00m, Point(trend, "2026-07").RollingThreeMonthAverage);
        Assert.Null(Point(trend, "2026-06").RollingThreeMonthAverage);
    }

    [Fact]
    public async Task An_account_with_no_confirmed_receipts_has_no_rolling_average_anywhere()
    {
        var world = new World();

        var trend = (await world.GetAsync()).Value;

        Assert.All(trend.Points, point => Assert.Null(point.RollingThreeMonthAverage));
        Assert.All(trend.Points, point => Assert.Null(point.RollingTwelveMonthAverage));
        Assert.Null(trend.CurrencyCode);
    }

    [Theory]
    [InlineData(TrendGranularity.Week)]
    [InlineData(TrendGranularity.Year)]
    public async Task A_chart_that_is_not_monthly_states_no_rolling_average_and_never_asks_for_one(
        TrendGranularity granularity)
    {
        var world = new World { Earliest = LongHistory };

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 10), 900.00m)];

        var trend = (await world.GetAsync(granularity, periods: 4)).Value;

        Assert.All(trend.Points, point => Assert.Null(point.RollingThreeMonthAverage));
        Assert.All(trend.Points, point => Assert.Null(point.RollingTwelveMonthAverage));

        Assert.Equal(trend.From, world.ReadModel.LastRead!.Value.From);
        Assert.Null(world.ReadModel.LastEarliestRead);
    }

    [Fact]
    public async Task A_weekly_trend_is_Monday_to_Sunday_buckets_ending_with_this_week()
    {
        var world = new World();

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 15), 80.00m)];

        var trend = (await world.GetAsync(TrendGranularity.Week, periods: 4)).Value;

        Assert.Equal(4, trend.Points.Count);
        Assert.Equal(new DateOnly(2026, 6, 22), trend.From);
        Assert.Equal(new DateOnly(2026, 7, 19), trend.To);
        Assert.Equal("2026-W29", trend.Points[^1].Key);
        Assert.Equal(80.00m, trend.Points[^1].TotalSpent);
    }

    [Fact]
    public async Task A_yearly_trend_is_calendar_years_ending_with_this_one()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2025, 3, 4), 500.00m),
            Row(new DateOnly(2026, 3, 4), 700.00m),
        ];

        var trend = (await world.GetAsync(TrendGranularity.Year, periods: 3)).Value;

        Assert.Equal(["2024", "2025", "2026"], trend.Points.Select(point => point.Key));
        Assert.Equal(decimal.Zero, trend.Points[0].TotalSpent);
        Assert.Equal(500.00m, trend.Points[1].TotalSpent);
        Assert.Equal(700.00m, trend.Points[2].TotalSpent);
        Assert.Equal(new DateOnly(2024, 1, 1), trend.From);
        Assert.Equal(new DateOnly(2026, 12, 31), trend.To);
    }

    [Fact]
    public async Task A_chart_whose_receipts_are_not_all_one_currency_has_no_currency()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 100.00m),
            Row(new DateOnly(2026, 6, 2), 100.00m, currencyCode: "EUR"),
        ];

        Assert.Null((await world.GetAsync()).Value.CurrencyCode);
    }

    [Fact]
    public async Task One_bucket_is_a_chart_and_it_is_the_running_one()
    {
        var world = new World();

        var trend = (await world.GetAsync(periods: 1)).Value;

        var point = Assert.Single(trend.Points);

        Assert.Equal("2026-07", point.Key);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(
            new GetSpendingTrend(Guid.Empty, TrendGranularity.Month, GetSpendingTrend.DefaultPeriods));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(GetSpendingTrend.MaximumPeriods + 1)]
    public async Task A_count_of_buckets_outside_the_bounds_is_refused(int periods)
    {
        var world = new World();

        var result = await world.GetAsync(periods: periods);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Null(world.ReadModel.LastRead);
    }

    [Fact]
    public async Task A_granularity_that_is_not_one_of_the_three_is_refused()
    {
        var world = new World();

        var result = await world.GetAsync((TrendGranularity)0);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Null(world.ReadModel.LastRead);
    }

    [Fact]
    public async Task The_largest_allowed_count_is_answered()
    {
        var world = new World();

        var trend = await world.GetAsync(periods: GetSpendingTrend.MaximumPeriods);

        Assert.True(trend.IsSuccess);
        Assert.Equal(GetSpendingTrend.MaximumPeriods, trend.Value.Points.Count);
    }

    private static SpendingTrendPoint Point(SpendingTrendView trend, string key) =>
        Assert.Single(trend.Points, point => point.Key == key);

    private static SpendingReceiptRow Row(
        DateOnly date,
        decimal? total,
        string? currencyCode = "SEK") =>
        new(ReceiptId.New(), date, total, total is null ? null : currencyCode, CategoryId: null, MerchantId: null);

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

        public DateOnly? Earliest
        {
            get => ReadModel.Earliest;
            init => ReadModel.Earliest = value;
        }

        public Task<Result<SpendingTrendView>> GetAsync(
            TrendGranularity granularity = TrendGranularity.Month,
            int periods = GetSpendingTrend.DefaultPeriods,
            CancellationToken cancellationToken = default) =>
            SendAsync(new GetSpendingTrend(Owner, granularity, periods), cancellationToken);

        public Task<Result<SpendingTrendView>> SendAsync(
            GetSpendingTrend query,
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

        public DateOnly? Earliest { get; set; }

        public (Guid UserId, DateOnly From, DateOnly To)? LastRead { get; private set; }

        public Guid? LastEarliestRead { get; private set; }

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
            CancellationToken cancellationToken = default)
        {
            LastEarliestRead = userId;

            return Task.FromResult(Earliest ?? Rows.Select(row => (DateOnly?)row.Date).Min());
        }

        public Task<IReadOnlyList<MerchantFirstVisit>> ReadMerchantFirstVisitsAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MerchantFirstVisit>>([]);
    }
}
