using System.Net;
using System.Text.Json;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminHealthEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task An_admin_gets_the_health_screen_shaped_the_way_P9_11_defined_it()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        api.AdminHealth.Data = new AdminHealthData(
            new AdminHealthDatabase(
                TotalBytes: 1_975_684_120,
                ImageStorageBytes: 1_718_878_310,
                LargestTables:
                [
                    new AdminHealthTableSize("ReceiptImages", 1_718_878_310),
                    new AdminHealthTableSize("ReceiptItems", 148_897_792),
                ]),
            new AdminHealthMigrations(
                IsCurrent: true,
                LatestAppliedMigration: "20260902174959_AuditLogEntries",
                PendingMigrations: []),
            new AdminHealthAnalysisProvider(
                "AzureDocumentIntelligence",
                AzureEndpointConfigured: true,
                AzureApiKeyConfigured: true));

        using var response = await api.GetAsync("/api/admin/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        var database = body.GetProperty("database");
        Assert.Equal(1_975_684_120, database.GetProperty("totalBytes").GetInt64());
        Assert.Equal(1_718_878_310, database.GetProperty("imageStorageBytes").GetInt64());

        var tables = database.GetProperty("largestTables").EnumerateArray().ToArray();
        Assert.Equal(2, tables.Length);
        Assert.Equal("ReceiptImages", tables[0].GetProperty("tableName").GetString());

        var migrations = body.GetProperty("migrations");
        Assert.True(migrations.GetProperty("isCurrent").GetBoolean());
        Assert.Equal(
            "20260902174959_AuditLogEntries",
            migrations.GetProperty("latestAppliedMigration").GetString());
        Assert.Equal(0, migrations.GetProperty("pendingMigrations").GetArrayLength());

        var provider = body.GetProperty("analysisProvider");
        Assert.Equal("AzureDocumentIntelligence", provider.GetProperty("provider").GetString());
        Assert.True(provider.GetProperty("azureEndpointConfigured").GetBoolean());
        Assert.True(provider.GetProperty("azureApiKeyConfigured").GetBoolean());

        var workers = body.GetProperty("workers").EnumerateArray().ToArray();
        Assert.Equal(8, workers.Length);
        Assert.All(
            workers,
            worker => Assert.Equal(JsonValueKind.Null, worker.GetProperty("lastRunAtUtc").ValueKind));

        Assert.True(body.GetProperty("uptimeSeconds").GetInt64() >= 0);

        Assert.Equal(1, api.AdminHealth.ReadCount);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_and_the_read_model_is_never_touched()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var response = await api.GetAsync("/api/admin/health");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, api.AdminHealth.ReadCount);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.ClientWithoutCookies.GetAsync(
            new Uri("/api/admin/health", UriKind.Relative));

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
