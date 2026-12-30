using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Returns;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Returns;

public class ListOpenReturnsTests
{
    private static readonly Guid Owner = Guid.Parse("b8b8b8b8-0000-4000-8000-000000000001");

    private static readonly DateTimeOffset Now = new(2026, 7, 14, 9, 41, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 7, 14);

    private static OpenReturnRow Row(DateOnly deadline, string? merchant = "Stadium") =>
        new(ReceiptId.New(), merchant, deadline.AddDays(-30), 899.00m, "SEK", deadline);

    [Fact]
    public async Task Each_row_carries_the_days_left_to_its_deadline_measured_against_the_clock()
    {
        var world = new World();

        world.Rows = [Row(Today.AddDays(10))];

        var view = Assert.Single((await world.ListAsync(new ListOpenReturns(Owner))).Value);

        Assert.Equal(10, view.DaysRemaining);
        Assert.Equal(Today.AddDays(10), view.ReturnDeadline);
        Assert.Equal(Today.AddDays(-20), view.PurchaseDate);
        Assert.Equal("Stadium", view.MerchantName);
        Assert.Equal(899.00m, view.TotalAmount);
        Assert.Equal("SEK", view.CurrencyCode);
    }

    [Fact]
    public async Task A_receipt_whose_deadline_is_today_has_zero_days_left_and_is_still_in_the_list()
    {
        var world = new World();

        world.Rows = [Row(Today)];

        var view = Assert.Single((await world.ListAsync(new ListOpenReturns(Owner))).Value);

        Assert.Equal(0, view.DaysRemaining);
    }

    [Fact]
    public async Task The_read_is_scoped_to_the_caller_and_made_as_of_today()
    {
        var world = new World();

        await world.ListAsync(new ListOpenReturns(Owner));

        Assert.Equal((Owner, Today), world.ReadModel.LastRead);
    }

    [Fact]
    public async Task The_order_is_the_read_models_and_is_left_untouched()
    {
        var world = new World();

        var soon = Row(Today.AddDays(3), "H&M");
        var later = Row(Today.AddDays(20), "Clas Ohlson");
        world.Rows = [soon, later];

        var names = (await world.ListAsync(new ListOpenReturns(Owner)))
            .Value
            .Select(view => view.MerchantName ?? string.Empty)
            .ToArray();

        Assert.Equal(["H&M", "Clas Ohlson"], names);
    }

    [Fact]
    public async Task A_caller_with_nothing_still_returnable_gets_an_empty_list()
    {
        var world = new World();

        var result = await world.ListAsync(new ListOpenReturns(Owner));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.ListAsync(new ListOpenReturns(Guid.Empty));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IOpenReturnsReadModel>(ReadModel);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeOpenReturnsReadModel ReadModel { get; } = new();

        public IReadOnlyList<OpenReturnRow> Rows
        {
            get => ReadModel.Rows;
            set => ReadModel.Rows = value;
        }

        public Task<Result<IReadOnlyList<OpenReturnView>>> ListAsync(
            ListOpenReturns query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }

    private sealed class FakeOpenReturnsReadModel : IOpenReturnsReadModel
    {
        public IReadOnlyList<OpenReturnRow> Rows { get; set; } = [];

        public (Guid UserId, DateOnly AsOf)? LastRead { get; private set; }

        public Task<IReadOnlyList<OpenReturnRow>> ReadOpenAsync(
            Guid userId,
            DateOnly asOf,
            CancellationToken cancellationToken = default)
        {
            LastRead = (userId, asOf);

            return Task.FromResult(Rows);
        }
    }
}
