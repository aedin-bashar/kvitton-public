using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class ListAdminReceiptsTests
{
    [Fact]
    public async Task The_page_number_becomes_a_skip_and_the_filter_passes_straight_through()
    {
        var world = new World();
        var owner = Guid.NewGuid();

        var result = await world.ListAsync(new ListAdminReceipts(
            ReceiptStatus.Failed,
            owner,
            ReceiptListOrder.OldestFirst,
            Page: 3,
            PageSize: 20));

        Assert.True(result.IsSuccess);

        var criteria = world.ReadModel.LastList!;
        Assert.Equal(ReceiptStatus.Failed, criteria.Status);
        Assert.Equal(owner, criteria.UserId);
        Assert.Equal(ReceiptListOrder.OldestFirst, criteria.Order);
        Assert.Equal(40, criteria.Skip);
        Assert.Equal(20, criteria.Take);
    }

    [Fact]
    public async Task An_empty_page_is_an_answer_not_a_failure()
    {
        var world = new World();

        var result = await world.ListAsync(new ListAdminReceipts(
            Status: null, UserId: null, ReceiptListOrder.NewestFirst, Page: 1, PageSize: 25));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Rows);
        Assert.Equal(0, result.Value.TotalCount);
    }

    [Fact]
    public async Task An_absurd_page_number_lands_on_an_empty_page_rather_than_a_negative_skip()
    {
        var world = new World();

        await world.ListAsync(new ListAdminReceipts(
            Status: null, UserId: null, ReceiptListOrder.NewestFirst, Page: 2_000_000_000, PageSize: 100));

        Assert.Equal(int.MaxValue, world.ReadModel.LastList!.Skip);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminReceiptReadModel>(ReadModel);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminReceiptReadModel ReadModel { get; } = new();

        public Task<Result<AdminReceiptPage>> ListAsync(
            ListAdminReceipts query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }
}
