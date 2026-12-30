using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Insights;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class BudgetEndpointTests
{
    private const string Email = "budgetnisse@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly CategoryId Groceries = new(Guid.Parse("c1000000-0000-4000-8000-000000000001"));

    private Guid _owner;

    [Fact]
    public async Task The_list_answers_each_budget_with_its_current_period_progress()
    {
        await using var api = await SignedInAsync();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);

        api.Budgets.Budgets.Add(Budget.Create(
            BudgetId.New(), _owner, Groceries, BudgetPeriodType.Monthly,
            Money.From(3000m, "SEK"), monthStart));

        api.SpendingInsights.Rows =
        [
            new(ReceiptId.New(), today, 1200m, "SEK", Groceries, MerchantId: null),
        ];

        using var response = await api.GetAsync("/api/budgets");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var row = document.RootElement.EnumerateArray().Single();

        Assert.Equal("monthly", row.GetProperty("periodType").GetString());
        Assert.Equal(Groceries.Value, row.GetProperty("categoryId").GetGuid());
        Assert.Equal(3000m, row.GetProperty("amountLimit").GetDecimal());
        Assert.Equal("SEK", row.GetProperty("currencyCode").GetString());
        Assert.True(row.GetProperty("isActive").GetBoolean());

        var progress = row.GetProperty("progress");
        Assert.Equal(1200m, progress.GetProperty("spent").GetDecimal());
        Assert.Equal(1800m, progress.GetProperty("remaining").GetDecimal());
        Assert.Equal(3000m, progress.GetProperty("limit").GetDecimal());
        Assert.False(progress.GetProperty("isOverBudget").GetBoolean());
    }

    [Fact]
    public async Task Creating_a_budget_answers_201_with_a_location_and_the_new_row()
    {
        await using var api = await SignedInAsync();

        var monthStart = new DateOnly(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);

        using var response = await api.PostAsync("/api/budgets", new
        {
            periodType = "monthly",
            amountLimit = 2500m,
            currencyCode = "SEK",
            startDate = monthStart,
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var id = document.RootElement.GetProperty("id").GetGuid();

        Assert.Equal($"/api/budgets/{id}", response.Headers.Location?.ToString());
        Assert.Equal(2500m, document.RootElement.GetProperty("amountLimit").GetDecimal());
        Assert.True(document.RootElement.GetProperty("categoryId").ValueKind is System.Text.Json.JsonValueKind.Null);
        Assert.Equal(1, api.UnitOfWork.Saves);

        var staged = Assert.Single(api.Budgets.Budgets);
        Assert.Equal(_owner, staged.UserId);
    }

    [Fact]
    public async Task A_period_that_is_not_monthly_or_weekly_is_a_validation_failure()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/budgets", new
        {
            periodType = "fortnightly",
            amountLimit = 1000m,
            currencyCode = "SEK",
            startDate = new DateOnly(2026, 8, 1),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_limit_that_is_not_positive_is_a_validation_failure()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/budgets", new
        {
            periodType = "monthly",
            amountLimit = 0m,
            currencyCode = "SEK",
            startDate = new DateOnly(2026, 8, 1),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Editing_a_budget_answers_200_with_the_updated_row()
    {
        await using var api = await SignedInAsync();

        var mine = Budget.Create(
            BudgetId.New(), _owner, Groceries, BudgetPeriodType.Monthly,
            Money.From(3000m, "SEK"), new DateOnly(2026, 8, 1));
        api.Budgets.Budgets.Add(mine);

        using var response = await api.PutAsync($"/api/budgets/{mine.Id.Value}", new
        {
            periodType = "weekly",
            amountLimit = 900m,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("weekly", document.RootElement.GetProperty("periodType").GetString());
        Assert.Equal(900m, document.RootElement.GetProperty("amountLimit").GetDecimal());
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Editing_a_budget_that_is_not_the_callers_is_a_404()
    {
        await using var api = await SignedInAsync();

        var theirs = Budget.Create(
            BudgetId.New(), Guid.NewGuid(), null, BudgetPeriodType.Monthly,
            Money.From(1000m, "SEK"), new DateOnly(2026, 8, 1));
        api.Budgets.Budgets.Add(theirs);

        foreach (var id in new[] { theirs.Id.Value, Guid.NewGuid() })
        {
            using var response = await api.PutAsync($"/api/budgets/{id}", new
            {
                periodType = "monthly",
                amountLimit = 1000m,
            });

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("budget.not_found", await AuthApiHarness.ErrorCodeAsync(response));
        }

        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Deleting_a_budget_answers_204_and_is_idempotent()
    {
        await using var api = await SignedInAsync();

        var mine = Budget.Create(
            BudgetId.New(), _owner, null, BudgetPeriodType.Monthly,
            Money.From(1000m, "SEK"), new DateOnly(2026, 8, 1));
        api.Budgets.Budgets.Add(mine);

        using var first = await api.DeleteAsync($"/api/budgets/{mine.Id.Value}");
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Single(api.Budgets.Removed);

        using var again = await api.DeleteAsync($"/api/budgets/{mine.Id.Value}");
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_every_route()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var list = await api.GetAsync("/api/budgets");
        using var create = await api.PostAsync("/api/budgets", new { periodType = "monthly" });
        using var edit = await api.PutAsync($"/api/budgets/{Guid.NewGuid()}", new { periodType = "monthly" });
        using var remove = await api.DeleteAsync($"/api/budgets/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, create.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, remove.StatusCode);
    }

    private async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        _owner = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User).Id;

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
