using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Categories;
using Kvitton.Application.Identity;
using Kvitton.Domain.Categories;

namespace Kvitton.Api.Tests.Endpoints;

public class CategoryRuleEndpointTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly DateTimeOffset Learned = new(2026, 8, 27, 9, 0, 0, TimeSpan.Zero);

    private Guid _owner;

    [Fact]
    public async Task The_answer_lists_the_callers_learned_rules_with_what_a_row_draws()
    {
        await using var api = await SignedInAsync();

        api.LearnedRules.Rows[_owner] =
        [
            new LearnedRuleRow(
                Guid.NewGuid(),
                "ICA Maxi Sickla",
                "ica maxi sickla",
                Guid.NewGuid(),
                "Livsmedel",
                "Groceries",
                "#0d9488",
                "shopping-cart",
                47,
                Learned),
        ];

        using var response = await api.GetAsync("/api/category-rules");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var row = document.RootElement.EnumerateArray().Single();

        Assert.Equal("ICA Maxi Sickla", row.GetProperty("merchant").GetString());
        Assert.Equal("ica maxi sickla", row.GetProperty("merchantKey").GetString());
        Assert.Equal("Livsmedel", row.GetProperty("categoryNameSv").GetString());
        Assert.Equal("Groceries", row.GetProperty("categoryNameEn").GetString());
        Assert.Equal("#0d9488", row.GetProperty("categoryColorHex").GetString());
        Assert.Equal(47, row.GetProperty("timesApplied").GetInt32());
        Assert.Equal(_owner, api.LearnedRules.Reads.Single());
    }

    [Fact]
    public async Task A_user_with_no_learned_rules_gets_an_empty_list()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/category-rules");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Empty(document.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task Deleting_a_learned_rule_answers_204_and_stages_the_removal()
    {
        await using var api = await SignedInAsync();

        var rule = CategoryRule.CreateUserRule(
            CategoryRuleId.New(), _owner, new CategoryId(Guid.NewGuid()), "circle k", Learned);
        api.CategoryRules.Rules.Add(rule);

        using var response = await api.DeleteAsync($"/api/category-rules/{rule.Id.Value}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Same(rule, Assert.Single(api.CategoryRules.Removed));
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Deleting_a_rule_that_is_not_there_still_answers_204_and_stages_nothing()
    {
        await using var api = await SignedInAsync();

        using var response = await api.DeleteAsync($"/api/category-rules/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(api.CategoryRules.Removed);
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Another_accounts_rule_cannot_be_deleted()
    {
        await using var api = await SignedInAsync();

        var theirs = CategoryRule.CreateUserRule(
            CategoryRuleId.New(), Guid.NewGuid(), new CategoryId(Guid.NewGuid()), "willys", Learned);
        api.CategoryRules.Rules.Add(theirs);

        using var response = await api.DeleteAsync($"/api/category-rules/{theirs.Id.Value}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(api.CategoryRules.Removed);
        Assert.Contains(theirs, api.CategoryRules.Rules);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_both_routes()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var list = await api.GetAsync("/api/category-rules");
        using var delete = await api.DeleteAsync($"/api/category-rules/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, delete.StatusCode);
    }

    private async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        _owner = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User).Id;

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
