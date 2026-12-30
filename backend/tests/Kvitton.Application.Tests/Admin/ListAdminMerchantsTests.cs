using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class ListAdminMerchantsTests
{
    [Fact]
    public async Task The_filter_search_and_page_are_passed_through_as_a_skip_take()
    {
        var world = new World();

        var result = await world.ListAsync(new ListAdminMerchants(
            AdminMerchantFilter.GeocodingFailures, "ica", Page: 3, PageSize: 20));

        Assert.True(result.IsSuccess);

        var criteria = world.Merchants.LastList;
        Assert.NotNull(criteria);
        Assert.Equal(AdminMerchantFilter.GeocodingFailures, criteria!.Filter);
        Assert.Equal("ica", criteria.Search);
        Assert.Equal(40, criteria.Skip);
        Assert.Equal(20, criteria.Take);
    }

    [Fact]
    public async Task An_empty_directory_is_an_answer_not_a_failure()
    {
        var world = new World();

        var result = await world.ListAsync(new ListAdminMerchants(
            AdminMerchantFilter.All, Search: null, Page: 1, PageSize: 25));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Rows);
        Assert.Equal(0, result.Value.TotalCount);
    }

    [Fact]
    public async Task A_page_below_one_is_refused()
    {
        var world = new World();

        var result = await world.ListAsync(new ListAdminMerchants(
            AdminMerchantFilter.All, Search: null, Page: 0, PageSize: 25));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task The_row_carries_the_directory_fields_the_view_draws()
    {
        var world = new World();

        var shop = Merchant.FirstSeen(MerchantName.From("ICA Maxi Sickla"), DateTimeOffset.UnixEpoch);
        world.Merchants.Page = new AdminMerchantPage(
            [
                new AdminMerchantRow(
                    shop.Id,
                    "ICA Maxi Sickla",
                    "ica maxi sickla",
                    "Uddvägen 2",
                    "131 54",
                    "Nacka",
                    "SE",
                    MerchantGeocodeStatus.Failed,
                    Latitude: null,
                    Longitude: null,
                    GeocodedAtUtc: null,
                    DefaultCategoryId: null,
                    CreatedAtUtc: DateTimeOffset.UnixEpoch,
                    ReceiptCount: 12),
            ],
            1);

        var result = await world.ListAsync(new ListAdminMerchants(
            AdminMerchantFilter.All, Search: null, Page: 1, PageSize: 25));

        var row = Assert.Single(result.Value.Rows);
        Assert.Equal("ICA Maxi Sickla", row.CanonicalName);
        Assert.Equal(MerchantGeocodeStatus.Failed, row.GeocodeStatus);
        Assert.Equal(12, row.ReceiptCount);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminMerchantReadModel>(Merchants);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminMerchantReadModel Merchants { get; } = new();

        public Task<Result<AdminMerchantPage>> ListAsync(
            ListAdminMerchants query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }
}
