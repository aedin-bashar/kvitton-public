using System.Net;
using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Kvitton.Api.Tests.AuthFlow;

public class AuthorisationTests
{
    private const string UserEmail = "vanlig@example.com";
    private const string AdminEmail = "chefen@example.com";
    private const string Password = "Str0ngPassword";

    private enum Access
    {
        Public,

        SignedIn,

        Verified,

        Admin,
    }

    private sealed record RouteFact(string Method, string Pattern, string Probe, Access Access);

    private static readonly RouteFact[] Inventory =
    [
        new("POST", "/api/receipts/{id:guid}/reanalyze",
            "/api/receipts/8f6f6d3a-0000-4000-8000-000000000002/reanalyze", Access.SignedIn),
        new("POST", "/api/auth/register", "/api/auth/register", Access.Public),
        new("POST", "/api/auth/login", "/api/auth/login", Access.Public),
        new("POST", "/api/auth/refresh", "/api/auth/refresh", Access.Public),
        new("POST", "/api/auth/logout", "/api/auth/logout", Access.Public),
        new("POST", "/api/auth/verify-email", "/api/auth/verify-email", Access.Public),
        new("POST", "/api/auth/resend-verification", "/api/auth/resend-verification", Access.Public),
        new("POST", "/api/auth/forgot-password", "/api/auth/forgot-password", Access.Public),
        new("POST", "/api/auth/reset-password", "/api/auth/reset-password", Access.Public),

        new("GET", "/api/auth/sessions", "/api/auth/sessions", Access.SignedIn),
        new(
            "DELETE",
            "/api/auth/sessions/{sessionId:guid}",
            "/api/auth/sessions/8f6f6d3a-0000-4000-8000-000000000001",
            Access.SignedIn),

        new("POST", "/api/auth/change-password", "/api/auth/change-password", Access.SignedIn),
        new("GET", "/api/auth/security", "/api/auth/security", Access.SignedIn),
        new("POST", "/api/auth/logout-others", "/api/auth/logout-others", Access.SignedIn),
        new("POST", "/api/auth/logout-all", "/api/auth/logout-all", Access.SignedIn),

        new("POST", "/api/receipts", "/api/receipts", Access.Verified),


        new(
            "GET",
            "/api/receipts/{id:guid}/image",
            "/api/receipts/8f6f6d3a-0000-4000-8000-000000000002/image",
            Access.SignedIn),
        new(
            "GET",
            "/api/receipts/{id:guid}/thumbnail",
            "/api/receipts/8f6f6d3a-0000-4000-8000-000000000002/thumbnail",
            Access.SignedIn),

        new("GET", "/api/receipts", "/api/receipts", Access.SignedIn),
        new(
            "GET",
            "/api/receipts/{id:guid}",
            "/api/receipts/8f6f6d3a-0000-4000-8000-000000000002",
            Access.SignedIn),

        new(
            "PUT",
            "/api/receipts/{id:guid}/extracted-data",
            "/api/receipts/8f6f6d3a-0000-4000-8000-000000000002/extracted-data",
            Access.SignedIn),


        new(
            "POST",
            "/api/receipts/{id:guid}/duplicate-resolution",
            "/api/receipts/8f6f6d3a-0000-4000-8000-000000000002/duplicate-resolution",
            Access.SignedIn),

        new(
            "PUT",
            "/api/receipts/{id:guid}/category",
            "/api/receipts/8f6f6d3a-0000-4000-8000-000000000002/category",
            Access.SignedIn),


        new(
            "DELETE",
            "/api/receipts/{id:guid}",
            "/api/receipts/8f6f6d3a-0000-4000-8000-000000000002",
            Access.SignedIn),

        new(
            "DELETE",
            "/api/receipts/location",
            "/api/receipts/location",
            Access.SignedIn),


        new("GET", "/api/categories", "/api/categories", Access.SignedIn),

        new("POST", "/api/categories", "/api/categories", Access.SignedIn),
        new(
            "PUT",
            "/api/categories/{id:guid}",
            "/api/categories/8f6f6d3a-0000-4000-8000-000000000002",
            Access.SignedIn),
        new("GET", "/api/category-rules", "/api/category-rules", Access.SignedIn),
        new(
            "DELETE",
            "/api/category-rules/{id:guid}",
            "/api/category-rules/8f6f6d3a-0000-4000-8000-000000000002",
            Access.SignedIn),

        new(
            "GET",
            "/api/insights/merchants/{merchantId:guid}",
            "/api/insights/merchants/8f6f6d3a-0000-4000-8000-000000000002",
            Access.SignedIn),

        new("GET", "/api/insights/summary", "/api/insights/summary", Access.SignedIn),

        new(
            "GET",
            "/api/insights/spending-trend",
            "/api/insights/spending-trend",
            Access.SignedIn),

        new(
            "GET",
            "/api/insights/by-category",
            "/api/insights/by-category",
            Access.SignedIn),

        new(
            "GET",
            "/api/insights/by-merchant",
            "/api/insights/by-merchant",
            Access.SignedIn),

        new(
            "GET",
            "/api/insights/items/top",
            "/api/insights/items/top",
            Access.SignedIn),
        new(
            "GET",
            "/api/insights/items/price-history",
            "/api/insights/items/price-history?normalisedName=mj%C3%B6lk",
            Access.SignedIn),

        new("GET", "/api/insights/vat", "/api/insights/vat", Access.SignedIn),

        new("GET", "/api/insights/places", "/api/insights/places", Access.SignedIn),

        new("GET", "/api/insights/trips", "/api/insights/trips", Access.SignedIn),

        new("GET", "/api/insights/calendar", "/api/insights/calendar", Access.SignedIn),

        new("GET", "/api/insights/forecast", "/api/insights/forecast", Access.SignedIn),

        new("GET", "/api/search", "/api/search?q=ica", Access.SignedIn),

        new("GET", "/api/me/profile", "/api/me/profile", Access.SignedIn),
        new("PUT", "/api/me/profile", "/api/me/profile", Access.SignedIn),

        new("GET", "/api/budgets", "/api/budgets", Access.SignedIn),
        new("POST", "/api/budgets", "/api/budgets", Access.SignedIn),
        new(
            "PUT",
            "/api/budgets/{id:guid}",
            "/api/budgets/8f6f6d3a-0000-4000-8000-000000000002",
            Access.SignedIn),
        new(
            "DELETE",
            "/api/budgets/{id:guid}",
            "/api/budgets/8f6f6d3a-0000-4000-8000-000000000002",
            Access.SignedIn),

        new("GET", "/api/warranties", "/api/warranties", Access.SignedIn),
        new("POST", "/api/warranties", "/api/warranties", Access.SignedIn),
        new(
            "PUT",
            "/api/warranties/{id:guid}",
            "/api/warranties/8f6f6d3a-0000-4000-8000-000000000003",
            Access.SignedIn),
        new(
            "DELETE",
            "/api/warranties/{id:guid}",
            "/api/warranties/8f6f6d3a-0000-4000-8000-000000000003",
            Access.SignedIn),

        new("GET", "/api/returns/open", "/api/returns/open", Access.SignedIn),

        new("POST", "/api/export/csv", "/api/export/csv", Access.SignedIn),

        new("POST", "/api/export/xlsx", "/api/export/xlsx", Access.SignedIn),

        new("POST", "/api/export/pdf", "/api/export/pdf", Access.SignedIn),

        new("POST", "/api/export/archive", "/api/export/archive", Access.SignedIn),

        new("GET", "/api/me/data-export", "/api/me/data-export", Access.SignedIn),

        new("DELETE", "/api/me", "/api/me", Access.SignedIn),

        new("GET", "/api/admin/dashboard", "/api/admin/dashboard", Access.Admin),

        new("GET", "/api/admin/users", "/api/admin/users", Access.Admin),
        new(
            "GET",
            "/api/admin/users/{id:guid}",
            "/api/admin/users/11111111-1111-1111-1111-111111111111",
            Access.Admin),

        new(
            "PUT",
            "/api/admin/users/{id:guid}/quota-cap",
            "/api/admin/users/11111111-1111-1111-1111-111111111111/quota-cap",
            Access.Admin),
        new(
            "POST",
            "/api/admin/users/{id:guid}/bonus-pages",
            "/api/admin/users/11111111-1111-1111-1111-111111111111/bonus-pages",
            Access.Admin),

        new(
            "POST",
            "/api/admin/users/{id:guid}/lock",
            "/api/admin/users/11111111-1111-1111-1111-111111111111/lock",
            Access.Admin),
        new(
            "POST",
            "/api/admin/users/{id:guid}/unlock",
            "/api/admin/users/11111111-1111-1111-1111-111111111111/unlock",
            Access.Admin),
        new(
            "PUT",
            "/api/admin/users/{id:guid}/roles",
            "/api/admin/users/11111111-1111-1111-1111-111111111111/roles",
            Access.Admin),
        new(
            "DELETE",
            "/api/admin/users/{id:guid}",
            "/api/admin/users/11111111-1111-1111-1111-111111111111",
            Access.Admin),

        new("GET", "/api/admin/receipts", "/api/admin/receipts", Access.Admin),
        new(
            "POST",
            "/api/admin/receipts/{id:guid}/requeue",
            "/api/admin/receipts/11111111-1111-1111-1111-111111111111/requeue",
            Access.Admin),

        new(
            "GET",
            "/api/admin/processing-attempts",
            "/api/admin/processing-attempts",
            Access.Admin),

        new("GET", "/api/admin/merchants", "/api/admin/merchants", Access.Admin),
        new(
            "PUT",
            "/api/admin/merchants/{id:guid}",
            "/api/admin/merchants/11111111-1111-1111-1111-111111111111",
            Access.Admin),
        new("POST", "/api/admin/merchants/merge", "/api/admin/merchants/merge", Access.Admin),

        new("GET", "/api/admin/categories", "/api/admin/categories", Access.Admin),
        new(
            "PUT",
            "/api/admin/categories/{id:guid}",
            "/api/admin/categories/11111111-1111-1111-1111-111111111111",
            Access.Admin),
        new("GET", "/api/admin/rules", "/api/admin/rules", Access.Admin),
        new("POST", "/api/admin/rules", "/api/admin/rules", Access.Admin),
        new(
            "PUT",
            "/api/admin/rules/{id:guid}",
            "/api/admin/rules/11111111-1111-1111-1111-111111111111",
            Access.Admin),
        new(
            "DELETE",
            "/api/admin/rules/{id:guid}",
            "/api/admin/rules/11111111-1111-1111-1111-111111111111",
            Access.Admin),

        new("GET", "/api/admin/health", "/api/admin/health", Access.Admin),

        new("GET", "/api/admin/settings", "/api/admin/settings", Access.Admin),
        new("PUT", "/api/admin/settings", "/api/admin/settings", Access.Admin),

        new("POST", "/api/admin/email/test", "/api/admin/email/test", Access.Admin),

        new("GET", "/api/admin/quota", "/api/admin/quota", Access.Admin),
        new("GET", "/api/admin/audit", "/api/admin/audit", Access.Admin),

        new("GET", "/{**path:nonfile:notapi}", "/receipts/42", Access.Public),
        new("HEAD", "/{**path:nonfile:notapi}", "/receipts/42", Access.Public),
    ];

    public static TheoryData<string, string> ProtectedRoutes =>
        Routes(Access.SignedIn, Access.Verified, Access.Admin);

    public static TheoryData<string, string> PublicRoutes => Routes(Access.Public);

    public static TheoryData<string, string> AdminRoutes => Routes(Access.Admin);

    [Fact]
    public async Task An_ordinary_user_is_refused_an_admin_route()
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(UserEmail, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(UserEmail, Password)).Dispose();

        using var response = await api.GetAsync(AdminRoute);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        Assert.Null(api.AdminDashboard.LastRead);
    }

    [Fact]
    public async Task An_admin_reaches_the_same_route()
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(AdminEmail, Password, emailVerified: true, KvittonRoles.Admin);

        (await api.LoginAsync(AdminEmail, Password)).Dispose();

        using var response = await api.GetAsync(AdminRoute);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.NotNull(api.AdminDashboard.LastRead);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal(8, document.RootElement.GetProperty("workers").GetArrayLength());
        Assert.Equal(30, document.RootElement.GetProperty("dailyProcessing").GetArrayLength());
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged_by_an_admin_route_rather_than_forbidden()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.ClientWithoutCookies.GetAsync(new Uri(AdminRoute, UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");
    }

    [Fact]
    public async Task A_role_granted_after_the_token_was_issued_takes_effect_only_on_refresh()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var account = api.Accounts.Add(UserEmail, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(UserEmail, Password)).Dispose();

        account.Roles.Add(KvittonRoles.Admin);

        using (var stale = await api.GetAsync(AdminRoute))
        {
            Assert.Equal(HttpStatusCode.Forbidden, stale.StatusCode);
        }

        using (var refreshed = await api.PostAsync("/api/auth/refresh"))
        {
            using var document = await AuthApiHarness.ReadJsonAsync(refreshed);

            api.AccessToken = document.RootElement.GetProperty("accessToken").GetString();
        }

        using var promoted = await api.GetAsync(AdminRoute);

        Assert.Equal(HttpStatusCode.OK, promoted.StatusCode);
    }

    [Fact]
    public async Task A_role_removed_after_the_token_was_issued_still_works_until_it_expires()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var account = api.Accounts.Add(AdminEmail, Password, emailVerified: true, KvittonRoles.Admin);

        (await api.LoginAsync(AdminEmail, Password)).Dispose();

        account.Roles.Remove(KvittonRoles.Admin);

        using (var stale = await api.GetAsync(AdminRoute))
        {
            Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        }

        using (var refreshed = await api.PostAsync("/api/auth/refresh"))
        {
            using var document = await AuthApiHarness.ReadJsonAsync(refreshed);

            api.AccessToken = document.RootElement.GetProperty("accessToken").GetString();
        }

        using var demoted = await api.GetAsync(AdminRoute);

        Assert.Equal(HttpStatusCode.Forbidden, demoted.StatusCode);
    }

    [Fact]
    public async Task A_role_that_differs_only_in_case_is_not_the_admin_role()
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(AdminEmail, Password, emailVerified: true, "admin");

        (await api.LoginAsync(AdminEmail, Password)).Dispose();

        using var response = await api.GetAsync(AdminRoute);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(AdminRoutes))]
    public async Task Every_admin_route_refuses_a_signed_in_non_admin_caller(string method, string path)
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(UserEmail, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(UserEmail, Password)).Dispose();

        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));

        using var response = await api.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task Every_mapped_route_is_classified_and_the_inventory_is_complete()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var mapped = api.MappedEndpoints
            .OfType<RouteEndpoint>()
            .SelectMany(MethodsOf, (endpoint, method) => $"{method} {Normalise(endpoint.RoutePattern.RawText)}")
            .ToHashSet(StringComparer.Ordinal);

        var declared = Inventory
            .Select(route => $"{route.Method} {Normalise(route.Pattern)}")
            .ToHashSet(StringComparer.Ordinal);

        Assert.True(
            mapped.SetEquals(declared),
            $"Routes mapped but not classified in this file's inventory: " +
            $"[{string.Join(", ", mapped.Except(declared, StringComparer.Ordinal).Order(StringComparer.Ordinal))}]. " +
            $"Classified but no longer mapped: " +
            $"[{string.Join(", ", declared.Except(mapped, StringComparer.Ordinal).Order(StringComparer.Ordinal))}]. " +
            "Add the route to Inventory with the access level it is meant to have — do not delete " +
            "the entry to make this pass.");
    }

    [Theory]
    [MemberData(nameof(ProtectedRoutes))]
    public async Task Every_protected_route_refuses_a_caller_with_no_token(string method, string path)
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));

        using var response = await api.ClientWithoutCookies.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");

        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [MemberData(nameof(ProtectedRoutes))]
    public async Task A_refresh_cookie_alone_does_not_open_a_protected_route(string method, string path)
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(UserEmail, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(UserEmail, Password)).Dispose();

        api.AccessToken = null;

        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));

        using var response = await api.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");
    }

    [Theory]
    [MemberData(nameof(PublicRoutes))]
    public async Task Every_public_route_still_answers_a_caller_with_no_token(string method, string path)
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));

        using var response = await api.ClientWithoutCookies.SendAsync(request);

        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");
    }

    [Fact]
    public async Task An_unverified_caller_cannot_upload_a_receipt()
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(UserEmail, Password, emailVerified: false, KvittonRoles.User);

        (await api.LoginAsync(UserEmail, Password)).Dispose();

        using (var refused = await api.PostAsync("/api/receipts"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

            Assert.Equal(string.Empty, await refused.Content.ReadAsStringAsync());
        }

        Assert.Empty(api.Receipts.Added);
        Assert.Empty(api.ReceiptImages.Added);
        Assert.Equal(0, api.UnitOfWork.Saves);

        api.Accounts.Find(UserEmail)!.EmailVerified = true;

        using (var refreshed = await api.PostAsync("/api/auth/refresh"))
        {
            using var document = await AuthApiHarness.ReadJsonAsync(refreshed);

            api.AccessToken = document.RootElement.GetProperty("accessToken").GetString();
        }

        using var admitted = await api.PostAsync("/api/receipts");

        Assert.Equal(HttpStatusCode.BadRequest, admitted.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(admitted));
    }

    [Fact]
    public async Task The_verified_email_policy_admits_a_verified_caller_and_refuses_an_unverified_one()
    {
        await using var api = await AuthApiHarness.StartAsync(MapProbeEndpoints);

        api.Accounts.Add(UserEmail, Password, emailVerified: false, KvittonRoles.User);

        (await api.LoginAsync(UserEmail, Password)).Dispose();

        using (var unverified = await api.GetAsync(ProbeVerifiedEmail))
        {
            Assert.Equal(HttpStatusCode.Forbidden, unverified.StatusCode);

            Assert.Equal(string.Empty, await unverified.Content.ReadAsStringAsync());
        }

        using (var browsing = await api.GetAsync("/api/auth/sessions"))
        {
            Assert.Equal(HttpStatusCode.OK, browsing.StatusCode);
        }

        api.Accounts.Find(UserEmail)!.EmailVerified = true;

        using (var refreshed = await api.PostAsync("/api/auth/refresh"))
        {
            using var document = await AuthApiHarness.ReadJsonAsync(refreshed);

            api.AccessToken = document.RootElement.GetProperty("accessToken").GetString();
        }

        using var verified = await api.GetAsync(ProbeVerifiedEmail);

        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
    }

    [Fact]
    public async Task Identity_RequireConfirmedEmail_false_turns_the_policy_into_an_ordinary_sign_in_check()
    {
        await using var api = await AuthApiHarness.StartAsync(
            MapProbeEndpoints,
            ("Identity:RequireConfirmedEmail", "false"));

        api.Accounts.Add(UserEmail, Password, emailVerified: false, KvittonRoles.User);

        (await api.LoginAsync(UserEmail, Password)).Dispose();

        using (var unverified = await api.GetAsync(ProbeVerifiedEmail))
        {
            Assert.Equal(HttpStatusCode.OK, unverified.StatusCode);
        }

        api.AccessToken = null;

        using var anonymous = await api.GetAsync(ProbeVerifiedEmail);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    private const string AdminRoute = "/api/admin/dashboard";

    private const string ProbeVerifiedEmail = "/api/probe/verified-email";

    private static void MapProbeEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints
            .MapGet(ProbeVerifiedEmail, () => "verified")
            .RequireAuthorization(KvittonPolicies.VerifiedEmail);
    }

    private static TheoryData<string, string> Routes(params Access[] levels)
    {
        var data = new TheoryData<string, string>();

        foreach (var route in Inventory.Where(route => levels.Contains(route.Access)))
        {
            data.Add(route.Method, route.Probe);
        }

        return data;
    }

    private static IEnumerable<string> MethodsOf(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"];

    private static string Normalise(string? pattern) => "/" + (pattern ?? string.Empty).TrimStart('/');
}
