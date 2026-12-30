using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Tests.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class ListAdminUsersTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task It_turns_the_page_into_an_offset_and_names_the_current_month()
    {
        var world = new World();

        _ = await world.ListAsync(new ListAdminUsers(
            Search: null,
            Verified: null,
            LockedOut: null,
            Role: null,
            Sort: AdminUserSort.EmailAscending,
            Page: 3,
            PageSize: 20));

        var criteria = Assert.IsType<AdminUserListCriteria>(world.ReadModel.LastList);

        Assert.Equal("2026-09", criteria.PeriodKey);
        Assert.Equal(Now, criteria.NowUtc);
        Assert.Equal(40, criteria.Skip);
        Assert.Equal(20, criteria.Take);
    }

    [Fact]
    public async Task The_filter_and_the_sort_pass_straight_through()
    {
        var world = new World();

        _ = await world.ListAsync(new ListAdminUsers(
            Search: "ica",
            Verified: true,
            LockedOut: false,
            Role: "Admin",
            Sort: AdminUserSort.PagesUsedDescending,
            Page: 1,
            PageSize: 25));

        var criteria = world.ReadModel.LastList!;

        Assert.Equal("ica", criteria.Search);
        Assert.True(criteria.Verified);
        Assert.False(criteria.LockedOut);
        Assert.Equal("Admin", criteria.Role);
        Assert.Equal(AdminUserSort.PagesUsedDescending, criteria.Sort);
    }

    [Fact]
    public async Task The_page_comes_back_whole_with_its_total()
    {
        var world = new World();

        world.ReadModel.Page = new AdminUserPage(
            [
                new AdminUserRow(
                    Guid.NewGuid(),
                    "a@kvitton.test",
                    EmailVerified: true,
                    LockedOut: false,
                    LockoutEndsAtUtc: null,
                    Roles: ["User"],
                    CreatedAtUtc: Now.AddMonths(-2),
                    PagesUsed: 4,
                    EffectiveCap: 25,
                    ReceiptCount: 6),
            ],
            TotalCount: 137);

        var page = (await world.ListAsync(Query())).Value;

        Assert.Equal(137, page.TotalCount);
        var row = Assert.Single(page.Rows);
        Assert.Equal("a@kvitton.test", row.Email);
        Assert.Equal(25, row.EffectiveCap);
    }

    private static ListAdminUsers Query() => new(
        Search: null,
        Verified: null,
        LockedOut: null,
        Role: null,
        Sort: AdminUserSort.EmailAscending,
        Page: 1,
        PageSize: ListAdminUsers.DefaultPageSize);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminUserReadModel>(ReadModel);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminUserReadModel ReadModel { get; } = new();

        public Task<Result<AdminUserPage>> ListAsync(
            ListAdminUsers query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }
}
