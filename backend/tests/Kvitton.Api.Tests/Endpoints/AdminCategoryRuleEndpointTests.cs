using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Kvitton.Domain.Categories;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminCategoryRuleEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly DateTimeOffset Now = new(2026, 9, 26, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_admin_gets_a_page_and_the_category_search_and_page_are_carried_through()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var categoryId = CategoryId.New();
        api.AdminCategoryRules.Page = new AdminCategoryRulePage(
            [
                new AdminCategoryRuleRow(
                    CategoryRuleId.New(), categoryId, "Livsmedel", "Groceries",
                    CategoryRuleMatchType.MerchantContains, "ica", 1, 47, Now),
            ],
            1);

        using var response = await api.GetAsync(
            $"/api/admin/rules?categoryId={categoryId.Value}&search=ica&page=2&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(2, body.GetProperty("page").GetInt32());
        Assert.Equal(1, body.GetProperty("totalCount").GetInt32());

        var row = body.GetProperty("rules")[0];
        Assert.Equal("ica", row.GetProperty("pattern").GetString());
        Assert.Equal("MerchantContains", row.GetProperty("matchType").GetString());
        Assert.Equal(47, row.GetProperty("timesApplied").GetInt32());

        var criteria = api.AdminCategoryRules.LastList!;
        Assert.Equal(categoryId, criteria.CategoryId);
        Assert.Equal("ica", criteria.Search);
        Assert.Equal(10, criteria.Skip);
    }

    [Fact]
    public async Task A_query_string_that_is_not_a_rule_search_is_rejected()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync("/api/admin/rules?page=not-a-number");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.AdminCategoryRules.LastList);
    }

    [Fact]
    public async Task An_admin_creates_a_rule_and_the_pattern_is_normalised()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var category = api.AdminCategoryStore.Seed(Category.CreateSystem(
            CategoryId.New(), "kladerskor", "Kläder & Skor", "Clothes & Shoes", "shirt", "#ec4899", 5));

        using var response = await api.PostAsync(
            "/api/admin/rules",
            new { categoryId = category.Id.Value, matchType = "MerchantContains", pattern = "H&M", priority = 4 });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("h m", document.RootElement.GetProperty("pattern").GetString());

        var rule = Assert.Single(api.AdminCategoryRuleStore.Added);
        Assert.Equal("h m", rule.Pattern);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.rule.created", entry.Action);
        Assert.Equal(AdminEmail, entry.ActorEmail);
    }

    [Fact]
    public async Task Creating_a_rule_for_an_unknown_category_is_admin_category_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PostAsync(
            "/api/admin/rules",
            new { categoryId = Guid.NewGuid(), matchType = "MerchantContains", pattern = "ICA", priority = 1 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.category_not_found", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AdminCategoryRuleStore.Added);
    }

    [Fact]
    public async Task An_unrecognised_match_type_is_rejected_without_a_dispatch()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PostAsync(
            "/api/admin/rules",
            new { categoryId = Guid.NewGuid(), matchType = "SomethingElse", pattern = "ICA", priority = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AdminCategoryStore.Reads);
    }

    [Fact]
    public async Task An_admin_edits_a_rule_and_the_audit_row_is_staged()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var groceries = api.AdminCategoryStore.Seed(Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));
        var fuel = api.AdminCategoryStore.Seed(Category.CreateSystem(
            CategoryId.New(), "drivmedel", "Drivmedel", "Fuel", "fuel", "#f97316", 2));
        var rule = api.AdminCategoryRuleStore.Seed(CategoryRule.CreateSystem(
            CategoryRuleId.New(), groceries.Id, CategoryRuleMatchType.MerchantContains, "circle k", 8, Now));

        using var response = await api.PutAsync(
            $"/api/admin/rules/{rule.Id.Value}",
            new { categoryId = fuel.Id.Value, matchType = "MerchantExact", pattern = "Circle K", priority = 3 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(fuel.Id, rule.CategoryId);
        Assert.Equal(CategoryRuleMatchType.MerchantExact, rule.MatchType);
        Assert.Equal("circle k", rule.Pattern);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.rule.updated", entry.Action);
        Assert.Equal(rule.Id.ToString(), entry.TargetId);
    }

    [Fact]
    public async Task Editing_an_id_that_names_no_system_rule_is_admin_rule_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PutAsync(
            $"/api/admin/rules/{Guid.NewGuid()}",
            new { categoryId = Guid.NewGuid(), matchType = "MerchantContains", pattern = "ica", priority = 1 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.rule_not_found", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_admin_deletes_a_rule_and_the_audit_row_is_staged()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var rule = api.AdminCategoryRuleStore.Seed(CategoryRule.CreateSystem(
            CategoryRuleId.New(), CategoryId.New(), CategoryRuleMatchType.MerchantContains, "ica", 1, Now));

        using var response = await api.DeleteAsync($"/api/admin/rules/{rule.Id.Value}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Single(api.AdminCategoryRuleStore.Removed);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.rule.deleted", entry.Action);
    }

    [Fact]
    public async Task Deleting_an_unknown_id_is_admin_rule_not_found_not_a_silent_204()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.DeleteAsync($"/api/admin/rules/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.rule_not_found", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task The_empty_guid_on_delete_is_the_same_not_found_without_a_dispatch()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.DeleteAsync($"/api/admin/rules/{Guid.Empty}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(api.AdminCategoryRuleStore.Reads);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_from_every_route()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var list = await api.GetAsync("/api/admin/rules");
        using var create = await api.PostAsync(
            "/api/admin/rules",
            new { categoryId = Guid.NewGuid(), matchType = "MerchantContains", pattern = "ICA", priority = 1 });
        using var edit = await api.PutAsync(
            $"/api/admin/rules/{Guid.NewGuid()}",
            new { categoryId = Guid.NewGuid(), matchType = "MerchantContains", pattern = "ICA", priority = 1 });
        using var delete = await api.DeleteAsync($"/api/admin/rules/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/admin/rules");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<AuthApiHarness> SignedInAsync(string role)
    {
        var api = await AuthApiHarness.StartAsync();

        var email = role == KvittonRoles.Admin ? AdminEmail : UserEmail;

        api.Accounts.Add(email, Password, emailVerified: true, role);

        (await api.LoginAsync(email, Password)).Dispose();

        return api;
    }
}
