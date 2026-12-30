using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Kvitton.Domain.Categories;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminCategoryEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task An_admin_gets_every_system_category()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var groceries = Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1);
        api.AdminCategories.Categories = [groceries];

        using var response = await api.GetAsync("/api/admin/categories");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var row = document.RootElement[0];

        Assert.Equal(groceries.Id.Value, row.GetProperty("id").GetGuid());
        Assert.Equal("Livsmedel", row.GetProperty("nameSv").GetString());
        Assert.Equal("Groceries", row.GetProperty("nameEn").GetString());
    }

    [Fact]
    public async Task An_admin_edits_a_category_and_the_audit_row_is_staged()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var category = api.AdminCategoryStore.Seed(Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));

        using var response = await api.PutAsync(
            $"/api/admin/categories/{category.Id.Value}",
            new
            {
                nameSv = "Mat & Livsmedel",
                nameEn = "Food & Groceries",
                iconName = "cart-2",
                colorHex = "#16a34a",
                isActive = false,
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Mat & Livsmedel", category.NameSv);
        Assert.False(category.IsActive);
        Assert.Equal(1, api.UnitOfWork.Saves);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.category.updated", entry.Action);
        Assert.Equal(category.Id.ToString(), entry.TargetId);
        Assert.Equal(AdminEmail, entry.ActorEmail);
    }

    [Fact]
    public async Task Editing_an_id_that_names_no_category_is_admin_category_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PutAsync(
            $"/api/admin/categories/{Guid.NewGuid()}",
            new { nameSv = "Mat", nameEn = "Food", iconName = "cart", colorHex = "#0d9488" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.category_not_found", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task The_empty_guid_is_the_same_not_found_without_a_dispatch()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PutAsync(
            $"/api/admin/categories/{Guid.Empty}",
            new { nameSv = "Mat", nameEn = "Food", iconName = "cart", colorHex = "#0d9488" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(api.AdminCategoryStore.Reads);
    }

    [Fact]
    public async Task A_body_missing_a_name_is_rejected()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var category = api.AdminCategoryStore.Seed(Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));

        using var response = await api.PutAsync(
            $"/api/admin/categories/{category.Id.Value}",
            new { nameEn = "Food", iconName = "cart", colorHex = "#0d9488" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal("Livsmedel", category.NameSv);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_from_every_route()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var list = await api.GetAsync("/api/admin/categories");
        using var edit = await api.PutAsync(
            $"/api/admin/categories/{Guid.NewGuid()}",
            new { nameSv = "Mat", nameEn = "Food", iconName = "cart", colorHex = "#0d9488" });

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);
        Assert.Empty(api.AdminCategoryStore.Reads);
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/admin/categories");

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
