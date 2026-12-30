using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminSettingsEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task An_admin_reads_the_settings_shaped_the_way_P9_12_defined_them()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        api.AdminSettings.Settings = new AdminSettings(false, 10, "Underhåll pågår.");

        using var response = await api.GetAsync("/api/admin/settings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.False(body.GetProperty("signupOpen").GetBoolean());
        Assert.Equal(10, body.GetProperty("defaultUserMonthlyPages").GetInt32());
        Assert.Equal("Underhåll pågår.", body.GetProperty("maintenanceBannerText").GetString());

        Assert.Equal(1, api.AdminSettings.ReadCount);
    }

    [Fact]
    public async Task An_admin_replaces_the_settings_and_the_audit_row_is_staged()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PutAsync(
            "/api/admin/settings",
            new { signupOpen = false, defaultUserMonthlyPages = 15, maintenanceBannerText = "Underhåll pågår." });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.False(body.GetProperty("signupOpen").GetBoolean());
        Assert.Equal(15, body.GetProperty("defaultUserMonthlyPages").GetInt32());
        Assert.Equal("Underhåll pågår.", body.GetProperty("maintenanceBannerText").GetString());

        var staged = Assert.Single(api.AdminSettings.Staged);
        Assert.False(staged.Settings.SignupOpen);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.settings.updated", entry.Action);
        Assert.Equal("AppSetting", entry.TargetType);
        Assert.Equal(AdminEmail, entry.ActorEmail);
        Assert.Equal(AuthApiHarness.CallerAddress, entry.IpAddress);

        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_missing_default_cap_is_validation_failed_and_nothing_is_staged()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PutAsync(
            "/api/admin/settings",
            new { signupOpen = true, maintenanceBannerText = (string?)null });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AdminSettings.Staged);
        Assert.Empty(api.AuditLog.Entries);
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_default_cap_outside_the_free_tier_is_validation_failed()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PutAsync(
            "/api/admin/settings",
            new { signupOpen = true, defaultUserMonthlyPages = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_and_the_store_is_never_touched()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var response = await api.GetAsync("/api/admin/settings");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, api.AdminSettings.ReadCount);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.ClientWithoutCookies.GetAsync(
            new Uri("/api/admin/settings", UriKind.Relative));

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
