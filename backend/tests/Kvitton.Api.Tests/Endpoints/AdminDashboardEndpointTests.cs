using System.Net;
using System.Text.Json;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminDashboardEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task An_admin_gets_the_dashboard_shaped_the_way_P9_03_defined_it()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        api.AdminDashboard.Data = new AdminDashboardData(
            new AdminUserCounts(Total: 12, Verified: 9, LockedOut: 1, Admins: 2),
            [
                new AdminReceiptStatusCount(ReceiptStatus.Confirmed, 88),
                new AdminReceiptStatusCount(ReceiptStatus.NeedsReview, 4),
            ],
            new AdminQuotaGauge(500, 120, 3, ProviderReportedExhausted: false, UsersWithUsage: 7, UsersAtCap: 1),
            [
                new AdminProcessingAttemptRecord(DateTimeOffset.UtcNow.AddDays(-1), ProcessingAttemptOutcome.Succeeded),
                new AdminProcessingAttemptRecord(DateTimeOffset.UtcNow.AddDays(-1), ProcessingAttemptOutcome.ProviderError),
            ],
            new AdminDataQuality(ConfirmedReceipts: 88, InconsistentTotals: 2, CorrectedReceipts: 25));

        using var response = await api.GetAsync("/api/admin/dashboard");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(12, body.GetProperty("users").GetProperty("total").GetInt32());
        Assert.Equal(3, body.GetProperty("users").GetProperty("unverified").GetInt32());
        Assert.Equal(2, body.GetProperty("users").GetProperty("admins").GetInt32());

        Assert.Equal(92, body.GetProperty("receipts").GetProperty("total").GetInt32());
        Assert.Equal(7, body.GetProperty("receipts").GetProperty("byStatus").GetArrayLength());

        var quota = body.GetProperty("quota");
        Assert.Equal(377, quota.GetProperty("remainingPages").GetInt32());
        Assert.Equal(1, quota.GetProperty("usersAtCap").GetInt32());

        var processing = body.GetProperty("processing");
        Assert.Equal(30, processing.GetProperty("windowDays").GetInt32());
        Assert.Equal(1, processing.GetProperty("succeeded").GetInt32());
        Assert.Equal(1, processing.GetProperty("failed").GetInt32());
        Assert.Equal(50.0m, processing.GetProperty("failureRatePercent").GetDecimal());

        Assert.Equal(2, body.GetProperty("dataQuality").GetProperty("inconsistentTotals").GetInt32());

        var workers = body.GetProperty("workers").EnumerateArray().ToArray();
        Assert.Equal(8, workers.Length);
        Assert.All(
            workers,
            worker => Assert.Equal(JsonValueKind.Null, worker.GetProperty("lastRunAtUtc").ValueKind));

        Assert.Equal(30, body.GetProperty("dailyProcessing").GetArrayLength());
        Assert.True(body.GetProperty("uptimeSeconds").GetInt64() >= 0);

        Assert.NotNull(api.AdminDashboard.LastRead);
        Assert.Equal(
            new CalendarMonthQuotaPeriodCalculator().PeriodKeyAt(DateTimeOffset.UtcNow),
            api.AdminDashboard.LastRead!.PeriodKey);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_and_the_read_model_is_never_touched()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var response = await api.GetAsync("/api/admin/dashboard");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(api.AdminDashboard.LastRead);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.ClientWithoutCookies.GetAsync(
            new Uri("/api/admin/dashboard", UriKind.Relative));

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
