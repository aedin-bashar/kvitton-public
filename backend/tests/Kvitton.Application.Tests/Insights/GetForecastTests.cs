using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Insights;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Insights;

public class GetForecastTests
{
    private static readonly Guid Owner = Guid.Parse("7a2b4d6e-0000-4000-8000-0000000000fb");

    private static readonly DateTimeOffset Now = new(2026, 7, 10, 9, 41, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_projection_is_the_daily_pace_carried_across_the_whole_month()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 150.00m),
            Row(new DateOnly(2026, 7, 10), 150.00m),
        ];

        var forecast = (await world.GetAsync()).Value;

        Assert.Equal(300.00m, forecast.SpentSoFar);
        Assert.Equal(10, forecast.DaysElapsed);
        Assert.Equal(31, forecast.DaysInMonth);
        Assert.Equal(930.00m, forecast.ProjectedTotal);
    }

    [Fact]
    public async Task A_receipt_after_today_is_not_counted_towards_the_pace()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 10), 100.00m),
            Row(new DateOnly(2026, 7, 20), 500.00m),
        ];

        var forecast = (await world.GetAsync()).Value;

        Assert.Equal(100.00m, forecast.SpentSoFar);
        Assert.Equal(1, forecast.ReceiptCount);
    }

    [Fact]
    public async Task Nothing_spent_yet_this_month_projects_to_zero()
    {
        var world = new World();

        var forecast = (await world.GetAsync()).Value;

        Assert.Equal(decimal.Zero, forecast.SpentSoFar);
        Assert.Equal(decimal.Zero, forecast.ProjectedTotal);
        Assert.Null(forecast.CurrencyCode);
    }

    [Fact]
    public async Task A_receipt_with_no_total_is_counted_and_says_so_and_adds_nothing_to_the_pace()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 5), 100.00m),
            Row(new DateOnly(2026, 7, 6), total: null),
        ];

        var forecast = (await world.GetAsync()).Value;

        Assert.Equal(100.00m, forecast.SpentSoFar);
        Assert.Equal(2, forecast.ReceiptCount);
        Assert.Equal(1, forecast.ReceiptsWithoutTotal);
    }

    [Fact]
    public async Task The_comparison_is_against_last_months_actual_total_not_a_second_projection()
    {
        var world = new World();

        world.ReadModel.Rows =
        [
            Row(new DateOnly(2026, 7, 1), 620.00m),
            Row(new DateOnly(2026, 6, 15), 1000.00m),
        ];

        var forecast = (await world.GetAsync()).Value;

        Assert.Equal(new DateOnly(2026, 6, 1), forecast.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 6, 30), forecast.PreviousTo);
        Assert.Equal(1000.00m, forecast.PreviousTotalSpent);
        Assert.Equal(1922.00m, forecast.ProjectedTotal);
        Assert.Equal(92.2m, forecast.ChangePercentage);
    }

    [Fact]
    public async Task A_previous_month_of_nothing_leaves_the_change_unstated_rather_than_infinite()
    {
        var world = new World();

        world.ReadModel.Rows = [Row(new DateOnly(2026, 7, 1), 100.00m)];

        Assert.Null((await world.GetAsync()).Value.ChangePercentage);
    }

    [Fact]
    public async Task The_year_and_month_are_the_ones_the_clock_is_in()
    {
        var world = new World();

        var forecast = (await world.GetAsync()).Value;

        Assert.Equal(2026, forecast.Year);
        Assert.Equal(7, forecast.Month);
        Assert.Equal(new DateOnly(2026, 7, 10), forecast.AsOf);
        Assert.Equal(new DateOnly(2026, 7, 1), forecast.From);
        Assert.Equal(new DateOnly(2026, 7, 31), forecast.To);
    }

    [Fact]
    public async Task The_read_spans_last_month_and_this_month_in_one_call()
    {
        var world = new World();

        await world.GetAsync();

        Assert.Equal(Owner, world.ReadModel.LastRead!.Value.UserId);
        Assert.Equal(new DateOnly(2026, 6, 1), world.ReadModel.LastRead.Value.From);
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

        Assert.Null((await world.GetAsync()).Value.CurrencyCode);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new GetForecast(Guid.Empty));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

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

        public Task<Result<ForecastView>> GetAsync(CancellationToken cancellationToken = default) =>
            SendAsync(new GetForecast(Owner), cancellationToken);

        public Task<Result<ForecastView>> SendAsync(
            GetForecast query,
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
