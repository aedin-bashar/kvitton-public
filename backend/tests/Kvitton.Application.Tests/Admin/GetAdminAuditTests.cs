using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class GetAdminAuditTests
{
    [Fact]
    public async Task It_turns_page_and_page_size_into_skip_and_take()
    {
        var world = new World();

        _ = await world.GetAsync(new GetAdminAudit(null, Page: 3, PageSize: 20));

        Assert.Equal(40, world.ReadModel.LastList?.Skip);
        Assert.Equal(20, world.ReadModel.LastList?.Take);
    }

    [Fact]
    public async Task The_search_term_passes_through_unchanged()
    {
        var world = new World();

        _ = await world.GetAsync(new GetAdminAudit("quota_cap_changed", Page: 1, PageSize: 25));

        Assert.Equal("quota_cap_changed", world.ReadModel.LastList?.Search);
    }

    [Fact]
    public async Task An_empty_trail_is_an_answer_not_a_refusal()
    {
        var world = new World();

        var result = await world.GetAsync(new GetAdminAudit(null, Page: 1, PageSize: 25));

        Assert.Empty(result.Value.Rows);
        Assert.Equal(0, result.Value.TotalCount);
    }

    [Fact]
    public async Task A_page_number_below_one_is_refused()
    {
        var world = new World();

        var result = await world.GetAsync(new GetAdminAudit(null, Page: 0, PageSize: 25));

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task A_page_size_over_the_maximum_is_refused_not_clamped()
    {
        var world = new World();

        var result = await world.GetAsync(new GetAdminAudit(null, Page: 1, PageSize: GetAdminAudit.MaxPageSize + 1));

        Assert.False(result.IsSuccess);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IAdminAuditReadModel>(ReadModel);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminAuditReadModel ReadModel { get; } = new();

        public Task<Result<AdminAuditPage>> GetAsync(
            GetAdminAudit request,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(request, cancellationToken);
    }
}
