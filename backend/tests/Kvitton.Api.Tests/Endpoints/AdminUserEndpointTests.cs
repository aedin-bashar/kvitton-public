using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Kvitton.Application.Quotas;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminUserEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly string PeriodKey =
        new CalendarMonthQuotaPeriodCalculator().PeriodKeyAt(DateTimeOffset.UtcNow);

    [Fact]
    public async Task An_admin_gets_a_page_shaped_the_way_P9_04_defined_it()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var id = Guid.NewGuid();

        api.AdminUsers.Page = new AdminUserPage(
            [
                new AdminUserRow(
                    id,
                    "a@kvitton.test",
                    EmailVerified: true,
                    LockedOut: false,
                    LockoutEndsAtUtc: null,
                    Roles: ["User"],
                    CreatedAtUtc: DateTimeOffset.UtcNow.AddMonths(-1),
                    PagesUsed: 3,
                    EffectiveCap: 25,
                    ReceiptCount: 9),
            ],
            TotalCount: 42);

        using var response = await api.GetAsync(
            "/api/admin/users?search=a&verified=true&locked=false&role=user&sort=pagesUsed&page=2&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(2, body.GetProperty("page").GetInt32());
        Assert.Equal(10, body.GetProperty("pageSize").GetInt32());
        Assert.Equal(42, body.GetProperty("totalCount").GetInt32());

        var user = body.GetProperty("users")[0];
        Assert.Equal(id, user.GetProperty("id").GetGuid());
        Assert.Equal("a@kvitton.test", user.GetProperty("email").GetString());
        Assert.Equal(25, user.GetProperty("effectiveCap").GetInt32());
        Assert.Equal("User", user.GetProperty("roles")[0].GetString());

        var criteria = api.AdminUsers.LastList!;
        Assert.Equal("a", criteria.Search);
        Assert.True(criteria.Verified);
        Assert.False(criteria.LockedOut);
        Assert.Equal(KvittonRoles.User, criteria.Role);
        Assert.Equal(AdminUserSort.PagesUsedDescending, criteria.Sort);
        Assert.Equal(10, criteria.Skip);
        Assert.Equal(10, criteria.Take);
        Assert.Equal(
            new CalendarMonthQuotaPeriodCalculator().PeriodKeyAt(DateTimeOffset.UtcNow),
            criteria.PeriodKey);
    }

    [Fact]
    public async Task A_query_string_that_is_not_an_account_search_is_rejected()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync("/api/admin/users?verified=maybe");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.AdminUsers.LastList);
    }

    [Fact]
    public async Task An_unknown_role_is_rejected_rather_than_silently_matching_nothing()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync("/api/admin/users?role=auditor");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_admin_gets_one_account_in_full()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var id = Guid.NewGuid();

        api.AdminUsers.Details[id] = new AdminUserDetail(
            id,
            "target@kvitton.test",
            EmailVerified: false,
            LockedOut: true,
            LockoutEndsAtUtc: DateTimeOffset.UtcNow.AddMinutes(10),
            FailedAccessAttempts: 5,
            Roles: ["User"],
            Profile: new AdminUserProfile("Målet", "en", "SEK", null, DateTimeOffset.UtcNow.AddYears(-1), DateTimeOffset.UtcNow),
            Quota: new AdminUserQuota("2026-09", CapOverride: null, BonusPages: 5, PagesUsed: 20, PagesReserved: 1, EffectiveCap: 30, PagesRemaining: 9),
            ReceiptsByStatus: [new AdminUserReceiptStatusCount(ReceiptStatus.Confirmed, 7)],
            ReceiptTotal: 7);

        using var response = await api.GetAsync($"/api/admin/users/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("target@kvitton.test", body.GetProperty("email").GetString());
        Assert.True(body.GetProperty("lockedOut").GetBoolean());
        Assert.Equal(5, body.GetProperty("failedAccessAttempts").GetInt32());
        Assert.Equal("en", body.GetProperty("profile").GetProperty("languageCode").GetString());
        Assert.Equal(30, body.GetProperty("quota").GetProperty("effectiveCap").GetInt32());
        Assert.Equal(9, body.GetProperty("quota").GetProperty("pagesRemaining").GetInt32());

        var receipts = body.GetProperty("receipts");
        Assert.Equal(7, receipts.GetProperty("total").GetInt32());
        Assert.Equal(7, receipts.GetProperty("byStatus").GetArrayLength());
        var confirmed = receipts.GetProperty("byStatus").EnumerateArray()
            .Single(row => row.GetProperty("status").GetString() == "confirmed");
        Assert.Equal(7, confirmed.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task An_id_that_names_no_account_is_admin_user_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync($"/api/admin/users/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.user_not_found", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task The_empty_guid_is_the_same_not_found_without_a_dispatch()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync($"/api/admin/users/{Guid.Empty}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.user_not_found", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.AdminUsers.LastDetailId);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_from_both_routes_and_the_read_model_is_never_touched()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var list = await api.GetAsync("/api/admin/users");
        using var detail = await api.GetAsync($"/api/admin/users/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, detail.StatusCode);
        Assert.Null(api.AdminUsers.LastList);
        Assert.Null(api.AdminUsers.LastDetailId);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.ClientWithoutCookies.GetAsync(
            new Uri("/api/admin/users", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");
    }

    [Fact]
    public async Task An_admin_sets_the_cap_and_the_audit_row_is_staged()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = Guid.NewGuid();
        api.AdminUsers.Quotas[target] = Quota();

        using var response = await api.PutAsync(
            $"/api/admin/users/{target}/quota-cap",
            new { capOverride = 40 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(PeriodKey, body.GetProperty("periodKey").GetString());

        var opened = Assert.Single(api.AdminUserQuota.Calls);
        Assert.Equal(target, opened.UserId);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.user.quota_cap_changed", entry.Action);
        Assert.Equal(target.ToString(), entry.TargetId);
        Assert.Equal(AdminEmail, entry.ActorEmail);
        Assert.Equal(AuthApiHarness.CallerAddress, entry.IpAddress);

        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Clearing_the_cap_sends_a_null_capOverride()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = Guid.NewGuid();
        api.AdminUsers.Quotas[target] = Quota();

        using var response = await api.PutAsync(
            $"/api/admin/users/{target}/quota-cap",
            new { capOverride = (int?)null });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("default", Assert.Single(api.AuditLog.Entries).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_negative_cap_is_validation_failed_and_nothing_is_staged()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = Guid.NewGuid();
        api.AdminUsers.Quotas[target] = Quota();

        using var response = await api.PutAsync(
            $"/api/admin/users/{target}/quota-cap",
            new { capOverride = -1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AuditLog.Entries);
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Setting_the_cap_for_an_unknown_id_is_admin_user_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PutAsync(
            $"/api/admin/users/{Guid.NewGuid()}/quota-cap",
            new { capOverride = 40 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.user_not_found", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AdminUserQuota.Calls);
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_from_setting_a_cap()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var response = await api.PutAsync(
            $"/api/admin/users/{Guid.NewGuid()}/quota-cap",
            new { capOverride = 40 });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(api.AdminUserQuota.Calls);
    }

    [Fact]
    public async Task An_admin_grants_bonus_pages_and_the_audit_row_names_the_grant()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = Guid.NewGuid();
        api.AdminUsers.Quotas[target] = Quota();

        using var response = await api.PostAsync(
            $"/api/admin/users/{target}/bonus-pages",
            new { pages = 10 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.user.bonus_pages_granted", entry.Action);
        Assert.Contains("10", entry.Detail, StringComparison.Ordinal);
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task A_grant_of_zero_or_fewer_pages_is_validation_failed(int pages)
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = Guid.NewGuid();
        api.AdminUsers.Quotas[target] = Quota();

        using var response = await api.PostAsync(
            $"/api/admin/users/{target}/bonus-pages",
            new { pages });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task Granting_bonus_pages_for_an_unknown_id_is_admin_user_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PostAsync(
            $"/api/admin/users/{Guid.NewGuid()}/bonus-pages",
            new { pages = 5 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.user_not_found", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_from_granting_bonus_pages()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var response = await api.PostAsync(
            $"/api/admin/users/{Guid.NewGuid()}/bonus-pages",
            new { pages = 5 });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(api.AdminUserQuota.Calls);
    }

    [Fact]
    public async Task An_admin_locks_an_account_and_the_audit_row_is_staged()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = api.Accounts.Add("target@example.com", Password, emailVerified: true, KvittonRoles.User);

        using var response = await api.PostAsync($"/api/admin/users/{target.Id}/lock");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(target.IsLockedOut);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.user.locked", entry.Action);
        Assert.Equal(target.Id.ToString(), entry.TargetId);
        Assert.Equal(AdminEmail, entry.ActorEmail);
        Assert.Equal(AuthApiHarness.CallerAddress, entry.IpAddress);
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Locking_an_account_revokes_its_live_sessions()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = api.Accounts.Add("target@example.com", Password, emailVerified: true, KvittonRoles.User);

        var adminToken = api.AccessToken;
        (await api.LoginAsync("target@example.com", Password)).Dispose();
        api.AccessToken = adminToken;

        Assert.Equal(1, api.RefreshTokens.LiveSessionCount(target.Id));

        using var response = await api.PostAsync($"/api/admin/users/{target.Id}/lock");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, api.RefreshTokens.LiveSessionCount(target.Id));
    }

    [Fact]
    public async Task Locking_an_unknown_id_is_admin_user_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PostAsync($"/api/admin/users/{Guid.NewGuid()}/lock");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.user_not_found", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task An_admin_cannot_lock_their_own_account()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var me = api.Accounts.Find(AdminEmail)!;

        using var response = await api.PostAsync($"/api/admin/users/{me.Id}/lock");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("admin.cannot_target_self", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.False(me.IsLockedOut);
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task An_admin_unlocks_an_account()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = api.Accounts.Add("target@example.com", Password, emailVerified: true, KvittonRoles.User);
        target.IsLockedOut = true;

        using var response = await api.PostAsync($"/api/admin/users/{target.Id}/unlock");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(target.IsLockedOut);
        Assert.Equal("admin.user.unlocked", Assert.Single(api.AuditLog.Entries).Action);
    }

    [Fact]
    public async Task An_admin_sets_an_account_role_set_normalising_the_wire_names()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = api.Accounts.Add("target@example.com", Password, emailVerified: true, KvittonRoles.User);

        using var response = await api.PutAsync(
            $"/api/admin/users/{target.Id}/roles",
            new { roles = new[] { "user", "admin" } });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([KvittonRoles.User, KvittonRoles.Admin], target.Roles);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.user.roles_changed", entry.Action);
        Assert.Contains("Admin", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_role_set_is_accepted_and_strips_every_role()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = api.Accounts.Add("target@example.com", Password, emailVerified: true, KvittonRoles.User);

        using var response = await api.PutAsync(
            $"/api/admin/users/{target.Id}/roles",
            new { roles = Array.Empty<string>() });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(target.Roles);
    }

    [Theory]
    [InlineData("auditor")]
    [InlineData("")]
    public async Task A_role_name_that_is_not_user_or_admin_is_validation_failed(string role)
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = api.Accounts.Add("target@example.com", Password, emailVerified: true, KvittonRoles.User);

        using var response = await api.PutAsync(
            $"/api/admin/users/{target.Id}/roles",
            new { roles = new[] { role } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task A_roles_body_with_no_roles_field_is_validation_failed()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = api.Accounts.Add("target@example.com", Password, emailVerified: true, KvittonRoles.User);

        using var response = await api.PutAsync($"/api/admin/users/{target.Id}/roles", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_admin_cannot_rewrite_their_own_roles()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var me = api.Accounts.Find(AdminEmail)!;

        using var response = await api.PutAsync(
            $"/api/admin/users/{me.Id}/roles",
            new { roles = new[] { "user" } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("admin.cannot_target_self", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Contains(KvittonRoles.Admin, me.Roles);
    }

    [Fact]
    public async Task An_admin_deletes_an_account_and_the_audit_row_carries_the_counts()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var target = api.Accounts.Add("target@example.com", Password, emailVerified: true, KvittonRoles.User);
        api.AccountEraser.Outcome = new Application.Privacy.AccountErasureOutcome("target@example.com", 8, 6);

        using var response = await api.DeleteAsync($"/api/admin/users/{target.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(target.Id, Assert.Single(api.AccountEraser.Erased));

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.user.deleted", entry.Action);
        Assert.Contains("8", entry.Detail, StringComparison.Ordinal);
        Assert.Contains("6", entry.Detail, StringComparison.Ordinal);
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Deleting_an_id_the_eraser_does_not_know_is_admin_user_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        api.AccountEraser.AccountGone = true;

        using var response = await api.DeleteAsync($"/api/admin/users/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.user_not_found", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_admin_cannot_delete_their_own_account()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var me = api.Accounts.Find(AdminEmail)!;

        using var response = await api.DeleteAsync($"/api/admin/users/{me.Id}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("admin.cannot_target_self", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AccountEraser.Erased);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_from_every_P9_06_route()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        var id = Guid.NewGuid();

        using var lockResponse = await api.PostAsync($"/api/admin/users/{id}/lock");
        using var unlockResponse = await api.PostAsync($"/api/admin/users/{id}/unlock");
        using var rolesResponse = await api.PutAsync($"/api/admin/users/{id}/roles", new { roles = new[] { "user" } });
        using var deleteResponse = await api.DeleteAsync($"/api/admin/users/{id}");

        Assert.Equal(HttpStatusCode.Forbidden, lockResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, unlockResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, rolesResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deleteResponse.StatusCode);
        Assert.Empty(api.AuditLog.Entries);
        Assert.Empty(api.AccountEraser.Erased);
    }

    private static AdminUserQuota Quota() => new(
        PeriodKey,
        CapOverride: null,
        BonusPages: 0,
        PagesUsed: 0,
        PagesReserved: 0,
        EffectiveCap: 25,
        PagesRemaining: 25);

    private static async Task<AuthApiHarness> SignedInAsync(string role)
    {
        var api = await AuthApiHarness.StartAsync();

        var email = role == KvittonRoles.Admin ? AdminEmail : UserEmail;

        api.Accounts.Add(email, Password, emailVerified: true, role);

        (await api.LoginAsync(email, Password)).Dispose();

        return api;
    }
}
