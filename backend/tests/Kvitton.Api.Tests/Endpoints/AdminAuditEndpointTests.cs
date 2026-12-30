using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminAuditEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task An_admin_gets_one_page_of_the_trail_shaped_the_way_P9_15_defined_it()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);
        var actorId = Guid.NewGuid();

        api.AdminAudit.Page = new AdminAuditPage(
            [
                new AdminAuditRow(
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow,
                    "demo.user@example.com",
                    "admin.user.quota_cap_changed",
                    "User",
                    actorId.ToString(),
                    "25 -> 40 sidor",
                    "81.229.1.2"),
            ],
            1);

        using var response = await api.GetAsync("/api/admin/audit?search=quota&page=1&pageSize=25");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(1, body.GetProperty("page").GetInt32());
        Assert.Equal(25, body.GetProperty("pageSize").GetInt32());
        Assert.Equal(1, body.GetProperty("totalCount").GetInt32());

        var entry = Assert.Single(body.GetProperty("entries").EnumerateArray());
        Assert.Equal("admin.user.quota_cap_changed", entry.GetProperty("action").GetString());
        Assert.Equal("demo.user@example.com", entry.GetProperty("actorEmail").GetString());

        Assert.Equal("quota", api.AdminAudit.LastList?.Search);
    }

    [Fact]
    public async Task Page_and_page_size_pass_through_to_skip_and_take()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync("/api/admin/audit?page=3&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(20, api.AdminAudit.LastList?.Skip);
        Assert.Equal(10, api.AdminAudit.LastList?.Take);
    }

    [Fact]
    public async Task A_non_numeric_page_is_a_malformed_query()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync("/api/admin/audit?page=not-a-number");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_and_the_read_model_is_never_touched()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var response = await api.GetAsync("/api/admin/audit");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(api.AdminAudit.LastList);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.ClientWithoutCookies.GetAsync(
            new Uri("/api/admin/audit", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");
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
