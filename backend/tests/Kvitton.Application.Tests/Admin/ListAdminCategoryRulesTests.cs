using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Domain.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class ListAdminCategoryRulesTests
{
    [Fact]
    public async Task The_category_search_and_page_are_passed_through_as_a_skip_take()
    {
        var world = new World();
        var categoryId = CategoryId.New();

        var result = await world.ListAsync(new ListAdminCategoryRules(
            categoryId, "ica", Page: 3, PageSize: 20));

        Assert.True(result.IsSuccess);

        var criteria = world.Rules.LastList;
        Assert.NotNull(criteria);
        Assert.Equal(categoryId, criteria!.CategoryId);
        Assert.Equal("ica", criteria.Search);
        Assert.Equal(40, criteria.Skip);
        Assert.Equal(20, criteria.Take);
    }

    [Fact]
    public async Task An_empty_directory_is_an_answer_not_a_failure()
    {
        var world = new World();

        var result = await world.ListAsync(new ListAdminCategoryRules(
            CategoryId: null, Search: null, Page: 1, PageSize: 25));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Rows);
        Assert.Equal(0, result.Value.TotalCount);
    }

    [Fact]
    public async Task A_page_below_one_is_refused()
    {
        var world = new World();

        var result = await world.ListAsync(new ListAdminCategoryRules(
            CategoryId: null, Search: null, Page: 0, PageSize: 25));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task The_row_carries_the_fields_the_view_draws()
    {
        var world = new World();
        var categoryId = CategoryId.New();

        world.Rules.Page = new AdminCategoryRulePage(
            [
                new AdminCategoryRuleRow(
                    CategoryRuleId.New(),
                    categoryId,
                    "Livsmedel",
                    "Groceries",
                    CategoryRuleMatchType.MerchantContains,
                    "ica",
                    Priority: 1,
                    TimesApplied: 47,
                    CreatedAtUtc: DateTimeOffset.UnixEpoch),
            ],
            1);

        var result = await world.ListAsync(new ListAdminCategoryRules(
            CategoryId: null, Search: null, Page: 1, PageSize: 25));

        var row = Assert.Single(result.Value.Rows);
        Assert.Equal("ica", row.Pattern);
        Assert.Equal(47, row.TimesApplied);
        Assert.Equal("Livsmedel", row.CategoryNameSv);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminCategoryRuleReadModel>(Rules);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminCategoryRuleReadModel Rules { get; } = new();

        public Task<Result<AdminCategoryRulePage>> ListAsync(
            ListAdminCategoryRules query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }
}
