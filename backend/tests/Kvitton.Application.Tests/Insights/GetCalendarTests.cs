using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Insights;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Insights;

public class GetCalendarTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000fa");

    private static readonly DateTimeOffset Now = new(2026, 7, 14, 9, 41, 0, TimeSpan.Zero);

    [Fact]
    public async Task Every_day_of_the_month_gets_a_square_whether_or_not_it_has_a_receipt()
    {
        var world = new World();

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 9), 250.50m)];

        var calendar = (await world.GetAsync(2026, 7)).Value;

        Assert.Equal(31, calendar.Days.Count);
        Assert.Equal(new DateOnly(2026, 7, 1), calendar.Days[0].Date);
        Assert.Equal(new DateOnly(2026, 7, 31), calendar.Days[^1].Date);

        var ninth = calendar.Days.Single(day => day.Date == new DateOnly(2026, 7, 9));
        Assert.Equal(250.50m, ninth.TotalSpent);
        Assert.Equal(1, ninth.ReceiptCount);

        var quiet = calendar.Days.Single(day => day.Date == new DateOnly(2026, 7, 10));
        Assert.Equal(decimal.Zero, quiet.TotalSpent);
        Assert.Equal(0, quiet.ReceiptCount);
        Assert.Equal(0, quiet.ReceiptsWithoutTotal);
    }

    [Fact]
    public async Task Two_receipts_on_the_same_day_are_one_square_summed()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 9), 100.00m),
            Row(new DateOnly(2026, 7, 9), 50.00m),
        ];

        var day = (await world.GetAsync(2026, 7)).Value.Days.Single(d => d.Date == new DateOnly(2026, 7, 9));

        Assert.Equal(150.00m, day.TotalSpent);
        Assert.Equal(2, day.ReceiptCount);
    }

    [Fact]
    public async Task A_receipt_with_no_total_is_counted_on_its_day_and_says_so()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 9), 100.00m),
            Row(new DateOnly(2026, 7, 9), total: null),
        ];

        var day = (await world.GetAsync(2026, 7)).Value.Days.Single(d => d.Date == new DateOnly(2026, 7, 9));

        Assert.Equal(100.00m, day.TotalSpent);
        Assert.Equal(2, day.ReceiptCount);
        Assert.Equal(1, day.ReceiptsWithoutTotal);
    }

    [Fact]
    public async Task A_month_with_nothing_in_it_is_thirty_one_zero_squares()
    {
        var world = new World();

        var calendar = (await world.GetAsync(2026, 7)).Value;

        Assert.Equal(31, calendar.Days.Count);
        Assert.All(calendar.Days, day => Assert.Equal(0, day.ReceiptCount));
        Assert.Equal(31, calendar.DaysWithoutPurchase);
        Assert.Null(calendar.CurrencyCode);
    }

    [Fact]
    public async Task Days_without_a_receipt_are_counted_across_the_month()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 10.00m),
            Row(new DateOnly(2026, 7, 2), 10.00m),
        ];

        Assert.Equal(29, (await world.GetAsync(2026, 7)).Value.DaysWithoutPurchase);
    }

    [Fact]
    public async Task A_leap_february_has_twenty_nine_days()
    {
        var world = new World();

        Assert.Equal(29, (await world.GetAsync(2028, 2)).Value.Days.Count);
    }

    [Fact]
    public async Task The_most_common_weekday_is_the_one_with_the_most_receipts()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 6), 10.00m),
            Row(new DateOnly(2026, 7, 13), 10.00m),
            Row(new DateOnly(2026, 7, 20), 10.00m),
            Row(new DateOnly(2026, 7, 9), 10.00m),
        ];

        Assert.Equal(DayOfWeek.Monday, (await world.GetAsync(2026, 7)).Value.MostCommonWeekday);
    }

    [Fact]
    public async Task A_tie_for_the_most_common_weekday_is_broken_by_the_earlier_iso_weekday()
    {
        var forwards = new World();
        forwards.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 6), 10.00m),
            Row(new DateOnly(2026, 7, 12), 10.00m),
        ];

        var backwards = new World();
        backwards.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 12), 10.00m),
            Row(new DateOnly(2026, 7, 6), 10.00m),
        ];

        Assert.Equal(DayOfWeek.Monday, (await forwards.GetAsync(2026, 7)).Value.MostCommonWeekday);
        Assert.Equal(DayOfWeek.Monday, (await backwards.GetAsync(2026, 7)).Value.MostCommonWeekday);
    }

    [Fact]
    public async Task A_month_with_nothing_in_it_has_no_most_common_weekday()
    {
        var world = new World();

        Assert.Null((await world.GetAsync(2026, 7)).Value.MostCommonWeekday);
    }

    [Fact]
    public async Task The_most_common_hour_is_the_one_with_the_most_timed_receipts()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 6), 10.00m, time: new TimeOnly(17, 30)),
            Row(new DateOnly(2026, 7, 9), 10.00m, time: new TimeOnly(17, 5)),
            Row(new DateOnly(2026, 7, 13), 10.00m, time: new TimeOnly(9, 0)),
        ];

        Assert.Equal(17, (await world.GetAsync(2026, 7)).Value.MostCommonHour);
    }

    [Fact]
    public async Task A_tie_for_the_most_common_hour_is_broken_by_the_earlier_hour()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 6), 10.00m, time: new TimeOnly(17, 0)),
            Row(new DateOnly(2026, 7, 9), 10.00m, time: new TimeOnly(9, 0)),
        ];

        Assert.Equal(9, (await world.GetAsync(2026, 7)).Value.MostCommonHour);
    }

    [Fact]
    public async Task Receipts_with_no_purchase_time_are_left_out_of_the_hour_figure_and_counted()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 6), 10.00m, time: null),
            Row(new DateOnly(2026, 7, 9), 10.00m, time: null),
            Row(new DateOnly(2026, 7, 13), 10.00m, time: new TimeOnly(17, 0)),
        ];

        var calendar = (await world.GetAsync(2026, 7)).Value;

        Assert.Equal(17, calendar.MostCommonHour);
        Assert.Equal(2, calendar.ReceiptsWithoutTime);
    }

    [Fact]
    public async Task A_month_with_no_timed_receipts_has_no_most_common_hour()
    {
        var world = new World();

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 6), 10.00m, time: null)];

        var calendar = (await world.GetAsync(2026, 7)).Value;

        Assert.Null(calendar.MostCommonHour);
        Assert.Equal(1, calendar.ReceiptsWithoutTime);
    }

    [Fact]
    public async Task A_request_that_names_no_month_gets_the_one_the_clock_is_in()
    {
        var world = new World();

        var calendar = (await world.SendAsync(new GetCalendar(Owner, null, null))).Value;

        Assert.Equal(2026, calendar.Year);
        Assert.Equal(7, calendar.Month);
        Assert.Equal(new DateOnly(2026, 7, 1), calendar.From);
        Assert.Equal(new DateOnly(2026, 7, 31), calendar.To);
    }

    [Fact]
    public async Task The_read_is_scoped_to_the_named_month_and_the_caller()
    {
        var world = new World();

        await world.GetAsync(2026, 7);

        Assert.Equal(Owner, world.ReadModel.LastRead!.Value.UserId);
        Assert.Equal(new DateOnly(2026, 7, 1), world.ReadModel.LastRead.Value.From);
        Assert.Equal(new DateOnly(2026, 7, 31), world.ReadModel.LastRead.Value.To);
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

        Assert.Null((await world.GetAsync(2026, 7)).Value.CurrencyCode);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new GetCalendar(Guid.Empty, 2026, 7));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_month_outside_one_to_twelve_is_refused()
    {
        var world = new World();

        var result = await world.SendAsync(new GetCalendar(Owner, 2026, 13));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Theory]
    [InlineData(2026, null)]
    [InlineData(null, 7)]
    public async Task A_half_stated_month_is_refused_rather_than_completed(int? year, int? month)
    {
        var world = new World();

        var result = await world.SendAsync(new GetCalendar(Owner, year, month));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static SpendingReceiptRow Row(
        DateOnly date,
        decimal? total,
        string? currencyCode = "SEK",
        TimeOnly? time = null) =>
        new(ReceiptId.New(), date, total, total is null ? null : currencyCode, CategoryId: null, MerchantId: null, time);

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

        public Task<Result<CalendarInsightsView>> GetAsync(
            int year,
            int month,
            CancellationToken cancellationToken = default) =>
            SendAsync(new GetCalendar(Owner, year, month), cancellationToken);

        public Task<Result<CalendarInsightsView>> SendAsync(
            GetCalendar query,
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
            Task.FromResult<DateOnly?>(null);

        public Task<IReadOnlyList<MerchantFirstVisit>> ReadMerchantFirstVisitsAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MerchantFirstVisit>>([]);
    }
}
