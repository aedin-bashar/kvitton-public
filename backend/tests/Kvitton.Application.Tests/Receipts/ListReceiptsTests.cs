using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Quotas;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class ListReceiptsTests
{
    private static readonly Guid Owner = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000ab01");

    private static readonly Guid Stranger = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000ab02");

    private static readonly DateTimeOffset Noon = new(2026, 8, 4, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(1, 25, 0)]
    [InlineData(2, 25, 25)]
    [InlineData(3, 25, 50)]
    [InlineData(7, 10, 60)]
    public async Task A_page_number_becomes_the_offset_the_query_needs(int page, int pageSize, int skip)
    {
        var world = new World();

        await world.ListAsync(page: page, pageSize: pageSize);

        var asked = Assert.NotNull(world.Receipts.LastList);

        Assert.Equal(skip, asked.Skip);
        Assert.Equal(pageSize, asked.Take);
    }

    [Fact]
    public async Task A_page_number_too_large_to_multiply_does_not_wrap_round_to_the_first_page()
    {
        var world = new World();

        await world.ListAsync(page: 2_000_000_000, pageSize: 100);

        var asked = Assert.NotNull(world.Receipts.LastList);

        Assert.Equal(int.MaxValue, asked.Skip);
    }

    [Fact]
    public async Task The_page_the_query_answers_is_the_page_that_comes_back()
    {
        var world = new World();

        var first = world.Store(Noon);
        var second = world.Store(Noon.AddMinutes(-5));

        var result = await world.ListAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal([first, second], result.Value.Items);
    }

    [Fact]
    public async Task The_total_is_the_whole_filter_and_not_the_page()
    {
        var world = new World();

        for (var minute = 0; minute < 7; minute++)
        {
            world.Store(Noon.AddMinutes(-minute));
        }

        var result = await world.ListAsync(page: 1, pageSize: 3);

        Assert.Equal(3, result.Value.Items.Count);
        Assert.Equal(7, result.Value.TotalCount);
    }

    [Fact]
    public async Task A_page_past_the_end_is_an_empty_success_and_not_a_refusal()
    {
        var world = new World();

        world.Store(Noon);

        var result = await world.ListAsync(page: 4, pageSize: 25);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Items);
        Assert.Equal(1, result.Value.TotalCount);
    }

    [Fact]
    public async Task Somebody_elses_receipts_are_not_in_the_page()
    {
        var world = new World();

        var mine = world.Store(Noon);
        world.Store(Noon.AddMinutes(-1), Stranger);

        var result = await world.ListAsync();

        Assert.Equal([mine], result.Value.Items);
        Assert.Equal(1, result.Value.TotalCount);
    }

    [Fact]
    public async Task A_status_filter_reaches_the_query()
    {
        var world = new World();

        await world.ListAsync(status: ReceiptStatus.NeedsReview);

        Assert.Equal(ReceiptStatus.NeedsReview, Assert.NotNull(world.Receipts.LastList).Status);
    }

    [Fact]
    public async Task No_status_filter_means_every_status()
    {
        var world = new World();

        var waiting = world.Store(Noon, status: ReceiptStatus.WaitingForQuota);
        var confirmed = world.Store(Noon.AddMinutes(-1), status: ReceiptStatus.Confirmed);

        var result = await world.ListAsync();

        Assert.Null(Assert.NotNull(world.Receipts.LastList).Status);
        Assert.Equal([waiting, confirmed], result.Value.Items);
    }

    [Theory]
    [InlineData(ReceiptListOrder.NewestFirst)]
    [InlineData(ReceiptListOrder.OldestFirst)]
    public async Task The_ordering_reaches_the_query(ReceiptListOrder order)
    {
        var world = new World();

        await world.ListAsync(order: order);

        Assert.Equal(order, Assert.NotNull(world.Receipts.LastList).Order);
    }

    [Fact]
    public async Task A_category_filter_reaches_the_query()
    {
        var world = new World();

        var groceries = CategoryId.New();

        await world.ListAsync(category: ReceiptCategoryFilter.For(groceries));

        var asked = Assert.NotNull(world.Receipts.LastList).Category;

        Assert.Equal(ReceiptCategoryFilterKind.Specific, asked.Kind);
        Assert.Equal(groceries, asked.CategoryId);
    }

    [Fact]
    public async Task The_uncategorised_filter_reaches_the_query()
    {
        var world = new World();

        await world.ListAsync(category: ReceiptCategoryFilter.Uncategorised);

        Assert.Equal(
            ReceiptCategoryFilterKind.Uncategorised,
            Assert.NotNull(world.Receipts.LastList).Category.Kind);
    }

    [Fact]
    public async Task No_category_filter_means_every_category()
    {
        var world = new World();

        await world.ListAsync();

        Assert.Equal(
            ReceiptCategoryFilterKind.Any,
            Assert.NotNull(world.Receipts.LastList).Category.Kind);
    }

    [Fact]
    public async Task The_query_is_given_the_callers_cancellation_token()
    {
        var world = new World();

        using var cancellation = new CancellationTokenSource();

        await world.ListAsync(cancellationToken: cancellation.Token);

        Assert.Equal(cancellation.Token, world.Receipts.LastListToken);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public async Task A_page_before_the_first_one_is_refused(int page)
    {
        var world = new World();

        var result = await world.ListAsync(page: page);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);

        Assert.Null(world.Receipts.LastList);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(ListReceipts.MaxPageSize + 1)]
    [InlineData(int.MaxValue)]
    public async Task A_page_size_outside_the_bounds_is_refused(int pageSize)
    {
        var world = new World();

        var result = await world.ListAsync(pageSize: pageSize);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Null(world.Receipts.LastList);
    }

    [Fact]
    public async Task The_largest_allowed_page_size_is_allowed()
    {
        var world = new World();

        var result = await world.ListAsync(pageSize: ListReceipts.MaxPageSize);

        Assert.True(result.IsSuccess);
        Assert.Equal(ListReceipts.MaxPageSize, Assert.NotNull(world.Receipts.LastList).Take);
    }

    [Fact]
    public async Task An_oversized_page_is_not_silently_clamped()
    {
        var world = new World();

        for (var minute = 0; minute < 3; minute++)
        {
            world.Store(Noon.AddMinutes(-minute));
        }

        var result = await world.ListAsync(pageSize: 500);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new ListReceipts(
            Guid.Empty,
            Status: null,
            Category: ReceiptCategoryFilter.Any,
            ReceiptListOrder.NewestFirst,
            Page: 1,
            PageSize: 25));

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

            services.AddSingleton<IReceiptRepository>(Receipts);

            services.AddSingleton<IQuotaPeriodRenewalService>(QuotaRenewal);
            services.AddSingleton<IClock>(new FakeClock(new DateTimeOffset(2026, 8, 7, 9, 30, 0, TimeSpan.Zero)));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeReceiptRepository Receipts { get; } = new();

        public FakeQuotaPeriodRenewalService QuotaRenewal { get; } = new();

        public ReceiptListItem Store(
            DateTimeOffset uploadedAtUtc,
            Guid? userId = null,
            ReceiptStatus status = ReceiptStatus.Queued)
        {
            var item = new ReceiptListItem(
                ReceiptId.New(),
                status,
                WaitingReason: null,
                FailureReason: null,
                NextAutomaticRetryAtUtc: null,
                uploadedAtUtc);

            Receipts.Listed.Add((userId ?? Owner, item));

            return item;
        }

        public Task<Result<ReceiptListPage>> ListAsync(
            ReceiptStatus? status = null,
            ReceiptCategoryFilter? category = null,
            ReceiptListOrder order = ReceiptListOrder.NewestFirst,
            int page = 1,
            int pageSize = 25,
            CancellationToken cancellationToken = default) =>
            SendAsync(
                new ListReceipts(
                    Owner,
                    status,
                    category ?? ReceiptCategoryFilter.Any,
                    order,
                    page,
                    pageSize),
                cancellationToken);

        public Task<Result<ReceiptListPage>> SendAsync(
            ListReceipts query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }
}
