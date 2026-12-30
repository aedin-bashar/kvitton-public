using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminQuotaEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task An_admin_gets_the_quota_screen_shaped_the_way_P9_15_defined_it()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var userId = Guid.NewGuid();
        var receiptId = ReceiptId.New();

        api.AdminQuota.Data = new AdminQuotaData(
            new AdminQuotaGauge(500, 327, 1, ProviderReportedExhausted: false, UsersWithUsage: 4, UsersAtCap: 1),
            [
                new AdminQuotaUserRow(
                    userId,
                    "anna.lindqvist@example.se",
                    ["User"],
                    PagesUsed: 25,
                    PagesReserved: 0,
                    CapOverride: null,
                    BonusPages: 0,
                    EffectiveCap: 25,
                    WaitingCount: 2),
            ],
            [
                new AdminQuotaWaitingRow(
                    receiptId,
                    userId,
                    "anna.lindqvist@example.se",
                    DateTimeOffset.UtcNow.AddDays(-3),
                    ReceiptWaitingReason.UserMonthlyCapReached,
                    DateTimeOffset.UtcNow.AddDays(4)),
            ]);

        using var response = await api.GetAsync("/api/admin/quota");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        var global = body.GetProperty("global");
        Assert.Equal(172, global.GetProperty("remainingPages").GetInt32());
        Assert.Equal(4, global.GetProperty("usersWithUsage").GetInt32());
        Assert.Equal(1, global.GetProperty("usersAtCap").GetInt32());

        var users = body.GetProperty("users").EnumerateArray().ToArray();
        var user = Assert.Single(users);
        Assert.Equal(userId, user.GetProperty("userId").GetGuid());
        Assert.Equal(25, user.GetProperty("effectiveCap").GetInt32());
        Assert.Equal(2, user.GetProperty("waitingCount").GetInt32());

        var queue = body.GetProperty("waitingQueue").EnumerateArray().ToArray();
        var waiting = Assert.Single(queue);
        Assert.Equal(receiptId.Value, waiting.GetProperty("receiptId").GetGuid());
        Assert.Equal("UserMonthlyCapReached", waiting.GetProperty("waitingReason").GetString());

        Assert.NotNull(api.AdminQuota.LastRead);
    }

    [Fact]
    public async Task An_empty_deployment_is_a_200_with_empty_tables()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync("/api/admin/quota");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Empty(body.GetProperty("users").EnumerateArray());
        Assert.Empty(body.GetProperty("waitingQueue").EnumerateArray());
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_and_the_read_model_is_never_touched()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var response = await api.GetAsync("/api/admin/quota");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(api.AdminQuota.LastRead);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.ClientWithoutCookies.GetAsync(
            new Uri("/api/admin/quota", UriKind.Relative));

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
