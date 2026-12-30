using Kvitton.Application;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Insights;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class InsightAggregationTests
{
    private readonly SqlServerDatabase _database;

    public InsightAggregationTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_named_month_counts_its_own_days_and_compares_with_the_month_before()
    {
        await using var world = World(At(2026, 7, 15));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world.SeedConfirmedAsync(user, new DateOnly(2026, 6, 30), 100m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 7, 1), 200m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 7, 31), 300m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 8, 1), 400m).ConfigureAwait(true);

        var view = await world
            .SendAsync(new GetSpendingSummary(user, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31)))
            .ConfigureAwait(true);

        Assert.Equal(new DateOnly(2026, 7, 1), view.From);
        Assert.Equal(new DateOnly(2026, 7, 31), view.To);
        Assert.Equal(500m, view.TotalSpent);
        Assert.Equal(2, view.ReceiptCount);

        Assert.Equal(new DateOnly(2026, 6, 1), view.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 6, 30), view.PreviousTo);
        Assert.Equal(100m, view.PreviousTotalSpent);
        Assert.Equal(1, view.PreviousReceiptCount);
        Assert.Equal(400m, view.ChangePercentage);
    }

    [RequiresSqlServerFact]
    public async Task The_default_period_rolls_over_the_year_boundary()
    {
        await using var world = World(At(2026, 1, 10));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world.SeedConfirmedAsync(user, new DateOnly(2025, 12, 31), 50m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 1, 1), 70m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 1, 31), 30m).ConfigureAwait(true);

        var view = await world.SendAsync(new GetSpendingSummary(user, null, null)).ConfigureAwait(true);

        Assert.Equal(new DateOnly(2026, 1, 1), view.From);
        Assert.Equal(new DateOnly(2026, 1, 31), view.To);
        Assert.Equal(100m, view.TotalSpent);
        Assert.Equal(2, view.ReceiptCount);

        Assert.Equal(new DateOnly(2025, 12, 1), view.PreviousFrom);
        Assert.Equal(new DateOnly(2025, 12, 31), view.PreviousTo);
        Assert.Equal(50m, view.PreviousTotalSpent);
    }

    [RequiresSqlServerFact]
    public async Task The_comparison_month_is_a_calendar_month_not_a_span_of_equal_length()
    {
        await using var world = World(At(2026, 3, 20));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world.SeedConfirmedAsync(user, new DateOnly(2026, 1, 31), 999m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 2, 1), 10m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 2, 28), 20m).ConfigureAwait(true);

        var view = await world
            .SendAsync(new GetSpendingSummary(user, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)))
            .ConfigureAwait(true);

        Assert.Equal(new DateOnly(2026, 2, 1), view.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 2, 28), view.PreviousTo);
        Assert.Equal(30m, view.PreviousTotalSpent);
        Assert.Equal(2, view.PreviousReceiptCount);
    }

    [RequiresSqlServerFact]
    public async Task The_trend_buckets_by_calendar_month_across_a_boundary()
    {
        await using var world = World(At(2026, 7, 15));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world.SeedConfirmedAsync(user, new DateOnly(2026, 6, 30), 100m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 7, 1), 200m).ConfigureAwait(true);

        var view = await world
            .SendAsync(new GetSpendingTrend(user, TrendGranularity.Month, 12))
            .ConfigureAwait(true);

        Assert.Equal(12, view.Points.Count);
        Assert.Equal("2025-08", view.Points[0].Key);
        Assert.Equal("2026-07", view.Points[^1].Key);

        Assert.Equal(100m, Point(view, "2026-06").TotalSpent);

        var newest = Point(view, "2026-07");
        Assert.Equal(new DateOnly(2026, 7, 1), newest.From);
        Assert.Equal(new DateOnly(2026, 7, 31), newest.To);
        Assert.Equal(200m, newest.TotalSpent);

        var quiet = Point(view, "2026-01");
        Assert.Equal(0m, quiet.TotalSpent);
        Assert.Equal(0, quiet.ReceiptCount);
    }

    [RequiresSqlServerFact]
    public async Task A_weekly_bar_uses_the_iso_week_year_across_the_new_year()
    {
        await using var world = World(At(2026, 1, 5));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world.SeedConfirmedAsync(user, new DateOnly(2025, 12, 29), 75m).ConfigureAwait(true);

        var view = await world
            .SendAsync(new GetSpendingTrend(user, TrendGranularity.Week, 3))
            .ConfigureAwait(true);

        Assert.Equal(
            new[] { "2025-W52", "2026-W01", "2026-W02" },
            view.Points.Select(point => point.Key).ToArray());
        Assert.Equal(75m, Point(view, "2026-W01").TotalSpent);
    }

    [RequiresSqlServerFact]
    public async Task The_forecast_on_the_first_of_the_month_measures_one_day_against_a_whole_month()
    {
        await using var world = World(At(2026, 3, 1, hour: 8));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world.SeedConfirmedAsync(user, new DateOnly(2026, 1, 15), 999m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 2, 10), 400m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 3, 1), 120m).ConfigureAwait(true);

        var view = await world.SendAsync(new GetForecast(user)).ConfigureAwait(true);

        Assert.Equal(2026, view.Year);
        Assert.Equal(3, view.Month);
        Assert.Equal(new DateOnly(2026, 3, 1), view.AsOf);
        Assert.Equal(1, view.DaysElapsed);
        Assert.Equal(31, view.DaysInMonth);
        Assert.Equal(120m, view.SpentSoFar);
        Assert.Equal(3720m, view.ProjectedTotal);

        Assert.Equal(new DateOnly(2026, 2, 1), view.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 2, 28), view.PreviousTo);
        Assert.Equal(400m, view.PreviousTotalSpent);
        Assert.Equal(1, view.PreviousReceiptCount);
    }

    [RequiresSqlServerFact]
    public async Task The_default_period_turns_over_on_a_utc_midnight()
    {
        await using var world = World(new DateTimeOffset(2026, 8, 1, 0, 15, 0, TimeSpan.Zero));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var view = await world.SendAsync(new GetSpendingSummary(user, null, null)).ConfigureAwait(true);

        Assert.Equal(new DateOnly(2026, 8, 1), view.From);
        Assert.Equal(new DateOnly(2026, 8, 31), view.To);
        Assert.Equal(new DateOnly(2026, 7, 1), view.PreviousFrom);
    }

    [RequiresSqlServerFact]
    public async Task A_late_evening_purchase_stays_on_its_printed_day()
    {
        await using var world = World(At(2026, 7, 20));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world
            .SeedConfirmedAsync(user, new DateOnly(2026, 7, 9), 250m, new TimeOnly(23, 45))
            .ConfigureAwait(true);
        await world
            .SeedConfirmedAsync(user, new DateOnly(2026, 7, 31), 90m, new TimeOnly(23, 59))
            .ConfigureAwait(true);

        var view = await world.SendAsync(new GetCalendar(user, 2026, 7)).ConfigureAwait(true);

        Assert.Equal(31, view.Days.Count);
        Assert.Equal(new DateOnly(2026, 7, 31), view.Days[^1].Date);
        Assert.Equal(1, Day(view, new DateOnly(2026, 7, 9)).ReceiptCount);
        Assert.Equal(250m, Day(view, new DateOnly(2026, 7, 9)).TotalSpent);
        Assert.Equal(1, Day(view, new DateOnly(2026, 7, 31)).ReceiptCount);
        Assert.Equal(23, view.MostCommonHour);
        Assert.Equal(0, view.ReceiptsWithoutTime);
    }

    [RequiresSqlServerFact]
    public async Task Purchase_times_are_not_rounded_across_the_day()
    {
        await using var world = World(At(2026, 5, 15));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world
            .SeedConfirmedAsync(user, new DateOnly(2026, 5, 2), 10m, new TimeOnly(0, 5))
            .ConfigureAwait(true);
        await world
            .SeedConfirmedAsync(user, new DateOnly(2026, 5, 2), 20m, new TimeOnly(0, 5))
            .ConfigureAwait(true);
        await world
            .SeedConfirmedAsync(user, new DateOnly(2026, 5, 2), 30m, new TimeOnly(23, 50))
            .ConfigureAwait(true);

        var view = await world.SendAsync(new GetCalendar(user, 2026, 5)).ConfigureAwait(true);

        Assert.Equal(3, Day(view, new DateOnly(2026, 5, 2)).ReceiptCount);
        Assert.Equal(0, view.MostCommonHour);
    }

    [RequiresSqlServerFact]
    public async Task A_purchase_date_round_trips_without_a_time_zone_shift()
    {
        await using var world = World(At(2026, 3, 20));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world.SeedConfirmedAsync(user, new DateOnly(2026, 3, 1), 42m).ConfigureAwait(true);

        var onTheDay = await world
            .SendAsync(new GetSpendingSummary(user, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 1)))
            .ConfigureAwait(true);

        Assert.Equal(1, onTheDay.ReceiptCount);
        Assert.Equal(42m, onTheDay.TotalSpent);

        var dayBefore = await world
            .SendAsync(new GetSpendingSummary(user, new DateOnly(2026, 2, 28), new DateOnly(2026, 2, 28)))
            .ConfigureAwait(true);

        Assert.Equal(0, dayBefore.ReceiptCount);
    }

    [RequiresSqlServerFact]
    public async Task An_empty_period_is_zero_spent_and_the_rest_is_null()
    {
        await using var world = World(At(2026, 9, 15));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var view = await world.SendAsync(new GetSpendingSummary(user, null, null)).ConfigureAwait(true);

        Assert.Equal(0m, view.TotalSpent);
        Assert.Equal(0, view.ReceiptCount);
        Assert.Equal(0, view.ReceiptsWithoutTotal);
        Assert.Null(view.CurrencyCode);
        Assert.Null(view.AverageReceipt);
        Assert.Null(view.MedianReceipt);
        Assert.Null(view.LargestReceipt);
        Assert.Null(view.LargestReceiptId);
        Assert.Equal(0m, view.PreviousTotalSpent);
        Assert.Equal(0, view.PreviousReceiptCount);
        Assert.Null(view.ChangePercentage);
    }

    [RequiresSqlServerFact]
    public async Task An_empty_calendar_month_is_a_full_grid_of_zero_days()
    {
        await using var world = World(At(2026, 5, 15));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var view = await world.SendAsync(new GetCalendar(user, 2026, 2)).ConfigureAwait(true);

        Assert.Equal(28, view.Days.Count);
        Assert.All(view.Days, day => Assert.Equal(0m, day.TotalSpent));
        Assert.All(view.Days, day => Assert.Equal(0, day.ReceiptCount));
        Assert.Equal(28, view.DaysWithoutPurchase);
        Assert.Null(view.MostCommonWeekday);
        Assert.Null(view.MostCommonHour);
        Assert.Equal(0, view.ReceiptsWithoutTime);
        Assert.Null(view.CurrencyCode);
    }

    [RequiresSqlServerFact]
    public async Task An_empty_account_has_a_full_series_of_zero_points()
    {
        await using var world = World(At(2026, 7, 15));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var view = await world
            .SendAsync(new GetSpendingTrend(user, TrendGranularity.Month, 12))
            .ConfigureAwait(true);

        Assert.Equal(12, view.Points.Count);
        Assert.All(view.Points, point => Assert.Equal(0m, point.TotalSpent));
        Assert.All(view.Points, point => Assert.Equal(0, point.ReceiptCount));
        Assert.All(view.Points, point => Assert.Null(point.RollingThreeMonthAverage));
        Assert.All(view.Points, point => Assert.Null(point.RollingTwelveMonthAverage));
        Assert.Null(view.CurrencyCode);
    }

    [RequiresSqlServerFact]
    public async Task A_quiet_month_between_two_active_ones_is_a_zero_bar_the_average_spans()
    {
        await using var world = World(At(2026, 7, 15));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world.SeedConfirmedAsync(user, new DateOnly(2026, 2, 10), 300m).ConfigureAwait(true);
        await world.SeedConfirmedAsync(user, new DateOnly(2026, 7, 5), 600m).ConfigureAwait(true);

        var view = await world
            .SendAsync(new GetSpendingTrend(user, TrendGranularity.Month, 12))
            .ConfigureAwait(true);

        Assert.Equal(0m, Point(view, "2026-03").TotalSpent);
        Assert.Equal(0, Point(view, "2026-04").ReceiptCount);
        Assert.Equal(300m, Point(view, "2026-02").TotalSpent);
        Assert.Equal(600m, Point(view, "2026-07").TotalSpent);

        Assert.Null(Point(view, "2026-03").RollingThreeMonthAverage);
        Assert.Equal(100m, Point(view, "2026-04").RollingThreeMonthAverage);
    }

    [RequiresSqlServerFact]
    public async Task A_forecast_with_two_empty_months_projects_zero_and_no_change()
    {
        await using var world = World(At(2026, 6, 10));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        var view = await world.SendAsync(new GetForecast(user)).ConfigureAwait(true);

        Assert.Equal(0m, view.SpentSoFar);
        Assert.Equal(0, view.ReceiptCount);
        Assert.Equal(0m, view.ProjectedTotal);
        Assert.Equal(10, view.DaysElapsed);
        Assert.Equal(30, view.DaysInMonth);
        Assert.Equal(0m, view.PreviousTotalSpent);
        Assert.Null(view.ChangePercentage);
        Assert.Null(view.CurrencyCode);
    }

    [RequiresSqlServerFact]
    public async Task An_empty_period_still_compares_against_a_previous_one_that_had_spending()
    {
        await using var world = World(At(2026, 7, 15));
        var user = await world.NewUserAsync().ConfigureAwait(true);

        await world.SeedConfirmedAsync(user, new DateOnly(2026, 6, 15), 500m).ConfigureAwait(true);

        var view = await world
            .SendAsync(new GetSpendingSummary(user, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31)))
            .ConfigureAwait(true);

        Assert.Equal(0m, view.TotalSpent);
        Assert.Equal(0, view.ReceiptCount);
        Assert.Null(view.AverageReceipt);
        Assert.Equal(500m, view.PreviousTotalSpent);
        Assert.Equal(1, view.PreviousReceiptCount);
        Assert.Equal(-100m, view.ChangePercentage);
    }

    private static DateTimeOffset At(int year, int month, int day, int hour = 12) =>
        new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    private static SpendingTrendPoint Point(SpendingTrendView view, string key) =>
        Assert.Single(view.Points, point => point.Key == key);

    private static CalendarDay Day(CalendarInsightsView view, DateOnly date) =>
        Assert.Single(view.Days, day => day.Date == date);

    private InsightsWorld World(DateTimeOffset now) => new(_database, now);

    private sealed class InsightsWorld : IAsyncDisposable
    {
        private readonly SqlServerDatabase _database;
        private readonly ServiceProvider _provider;

        public InsightsWorld(SqlServerDatabase database, DateTimeOffset now)
        {
            _database = database;

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{KvittonDbContext.ConnectionStringName}"] = database.ConnectionString,
                })
                .Build();

            var services = new ServiceCollection();

            services.AddLogging();

            services.AddKvittonApplication();
            services.AddKvittonPersistence(configuration);

            services.AddSingleton<IClock>(new FixedClock(now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public async ValueTask DisposeAsync() => await _provider.DisposeAsync().ConfigureAwait(false);

        public async Task<Guid> NewUserAsync()
        {
            var id = Guid.NewGuid();
            var address = $"insight-aggregation-{id:N}@kvitton.test";

            await using var context = _database.CreateContext();

            context.Users.Add(new ApplicationUser(address)
            {
                Id = id,
                Email = address,
                NormalizedUserName = address.ToUpperInvariant(),
                NormalizedEmail = address.ToUpperInvariant(),
                EmailConfirmed = true,
                SecurityStamp = Guid.NewGuid().ToString("N"),
            });

            await context.SaveChangesAsync().ConfigureAwait(true);

            return id;
        }

        public async Task SeedConfirmedAsync(
            Guid userId,
            DateOnly? date,
            decimal? total,
            TimeOnly? time = null,
            string currency = "SEK")
        {
            var instant = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
            var receipt = Receipt.Upload(ReceiptId.New(), userId, instant);

            receipt.Queue(instant.AddSeconds(1));
            receipt.BeginProcessing(instant.AddSeconds(2));
            receipt.RecordExtraction(
                new ReceiptReading
                {
                    Merchant = ExtractedField<MerchantName>.Extracted(
                        MerchantName.From("Testbutik"), 0.97m, "Testbutik"),
                    TransactionDate = date is { } day
                        ? ExtractedField<DateOnly>.Extracted(day, 0.98m)
                        : null,
                    TransactionTime = time is { } clock
                        ? ExtractedField<TimeOnly>.Extracted(clock, 0.98m)
                        : null,
                    Total = total is { } amount
                        ? ExtractedField<Money>.Extracted(Money.From(amount, currency), 0.98m)
                        : null,
                },
                instant.AddSeconds(3));
            receipt.CompleteExtraction(instant.AddSeconds(4));
            receipt.Confirm(instant.AddSeconds(5));

            await using var context = _database.CreateContext();

            context.Receipts.Add(receipt);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        public async Task<TView> SendAsync<TView>(IRequest<Result<TView>> request)
        {
            await using var scope = _provider.CreateAsyncScope();

            var result = await scope.ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(request, CancellationToken.None)
                .ConfigureAwait(true);

            Assert.True(result.IsSuccess, $"{request.GetType().Name} failed with {result}.");

            return result.Value;
        }
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTimeOffset now) => UtcNow = now;

        public DateTimeOffset UtcNow { get; }
    }
}
