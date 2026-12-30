using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Domain.Categories;

namespace Kvitton.Api.Tests.Endpoints;

public class CategoryEndpointTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";

    private Guid _owner;

    [Fact]
    public async Task The_answer_lists_every_category_in_sort_order_with_what_a_picker_draws()
    {
        await using var api = await SignedInAsync();

        api.Categories.Categories.Add(SystemCategory(
            "restaurang-cafe", "Restaurang & Café", "Restaurants & Cafés", "utensils", "#6366f1", 2));
        api.Categories.Categories.Add(SystemCategory(
            "livsmedel", "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1));

        using var response = await api.GetAsync("/api/categories");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var categories = document.RootElement.EnumerateArray().ToArray();

        Assert.Equal(2, categories.Length);

        Assert.Equal("livsmedel", categories[0].GetProperty("key").GetString());
        Assert.Equal("Livsmedel", categories[0].GetProperty("nameSv").GetString());
        Assert.Equal("Groceries", categories[0].GetProperty("nameEn").GetString());
        Assert.Equal("shopping-cart", categories[0].GetProperty("iconName").GetString());
        Assert.Equal("#0d9488", categories[0].GetProperty("colorHex").GetString());
        Assert.True(categories[0].GetProperty("isSystem").GetBoolean());
        Assert.True(categories[0].GetProperty("isActive").GetBoolean());
        Assert.True(categories[0].TryGetProperty("id", out var id) && id.GetGuid() != Guid.Empty);

        Assert.Equal("restaurang-cafe", categories[1].GetProperty("key").GetString());
    }

    [Fact]
    public async Task Each_row_carries_the_agreed_shape_and_nothing_more()
    {
        await using var api = await SignedInAsync();

        api.Categories.Categories.Add(SystemCategory(
            "livsmedel", "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1));

        using var response = await api.GetAsync("/api/categories");

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var row = document.RootElement.EnumerateArray().Single();

        List<string> expected =
            ["id", "key", "nameSv", "nameEn", "iconName", "colorHex", "isSystem", "isActive"];

        Assert.Equal(
            expected,
            row.EnumerateObject().Select(property => property.Name).ToList());
    }

    [Fact]
    public async Task A_retired_personal_category_is_hidden_unless_the_manage_flag_is_set()
    {
        await using var api = await SignedInAsync();

        var mine = Category.CreatePersonal(
            CategoryId.New(), _owner, "Fika på jobbet", "Coffee at work", "coffee", "#64748b");
        mine.Edit("Fika på jobbet", "Coffee at work", "coffee", "#64748b", isActive: false);
        api.Categories.Categories.Add(mine);

        using var hidden = await api.GetAsync("/api/categories");
        using var hiddenDoc = await AuthApiHarness.ReadJsonAsync(hidden);
        Assert.Empty(hiddenDoc.RootElement.EnumerateArray());

        using var shown = await api.GetAsync("/api/categories?includeRetired=true");
        using var shownDoc = await AuthApiHarness.ReadJsonAsync(shown);
        var row = shownDoc.RootElement.EnumerateArray().Single();
        Assert.False(row.GetProperty("isSystem").GetBoolean());
        Assert.False(row.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task An_includeRetired_value_that_is_not_a_boolean_is_rejected()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/categories?includeRetired=maybe");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Creating_a_category_answers_201_with_a_location_and_the_new_row()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/categories", new
        {
            nameSv = "Fika på jobbet",
            nameEn = "Coffee at work",
            iconName = "coffee",
            colorHex = "#64748b",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var id = document.RootElement.GetProperty("id").GetGuid();

        Assert.Equal($"/api/categories/{id}", response.Headers.Location?.ToString());
        Assert.Equal("Fika på jobbet", document.RootElement.GetProperty("nameSv").GetString());
        Assert.False(document.RootElement.GetProperty("isSystem").GetBoolean());
        Assert.True(document.RootElement.GetProperty("isActive").GetBoolean());
        Assert.Equal(1, api.UnitOfWork.Saves);

        var staged = Assert.Single(api.Categories.Categories);
        Assert.Equal(_owner, staged.UserId);
    }

    [Fact]
    public async Task Creating_a_category_with_a_bad_colour_is_a_validation_failure()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/categories", new
        {
            nameSv = "Fika",
            nameEn = "Coffee",
            iconName = "coffee",
            colorHex = "teal",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Editing_a_personal_category_answers_200_with_the_updated_row()
    {
        await using var api = await SignedInAsync();

        var mine = Category.CreatePersonal(
            CategoryId.New(), _owner, "Fika", "Coffee", "coffee", "#64748b");
        api.Categories.Categories.Add(mine);

        using var response = await api.PutAsync($"/api/categories/{mine.Id.Value}", new
        {
            nameSv = "Fika på jobbet",
            nameEn = "Coffee at work",
            iconName = "cup",
            colorHex = "#0d9488",
            isActive = true,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("Fika på jobbet", document.RootElement.GetProperty("nameSv").GetString());
        Assert.Equal("#0d9488", document.RootElement.GetProperty("colorHex").GetString());
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Editing_a_category_that_is_not_the_callers_is_a_404()
    {
        await using var api = await SignedInAsync();

        var system = SystemCategory("livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1);
        var someoneElses = Category.CreatePersonal(
            CategoryId.New(), Guid.NewGuid(), "Deras", "Theirs", "tag", "#111111");
        api.Categories.Categories.Add(system);
        api.Categories.Categories.Add(someoneElses);

        foreach (var id in new[] { system.Id.Value, someoneElses.Id.Value, Guid.NewGuid() })
        {
            using var response = await api.PutAsync($"/api/categories/{id}", new
            {
                nameSv = "X",
                nameEn = "X",
                iconName = "x",
                colorHex = "#000000",
                isActive = true,
            });

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("category.not_found", await AuthApiHarness.ErrorCodeAsync(response));
        }

        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_every_route()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var list = await api.GetAsync("/api/categories");
        using var create = await api.PostAsync("/api/categories", new { nameSv = "x" });
        using var edit = await api.PutAsync($"/api/categories/{Guid.NewGuid()}", new { nameSv = "x" });

        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, create.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, edit.StatusCode);
    }

    [Fact]
    public async Task The_list_is_not_cached()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/categories");

        Assert.Null(response.Headers.CacheControl);
    }

    private static Category SystemCategory(
        string key,
        string nameSv,
        string nameEn,
        string iconName,
        string colorHex,
        int sortOrder) =>
        Category.CreateSystem(
            new CategoryId(Guid.NewGuid()),
            key,
            nameSv,
            nameEn,
            iconName,
            colorHex,
            sortOrder);

    private async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        _owner = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User).Id;

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
