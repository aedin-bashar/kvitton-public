using System.Net;
using System.Text.Json;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminProcessingAttemptEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_admin_gets_a_page_the_summary_and_the_filter_is_carried_through()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var receipt = ReceiptId.New();
        api.AdminProcessingAttempts.Page = new AdminProcessingAttemptPage(
            [Row(receipt, ProcessingAttemptOutcome.ProviderError)],
            TotalCount: 1,
            WindowOutcomeCounts:
            [
                new AdminProcessingAttemptOutcomeCount(ProcessingAttemptOutcome.Succeeded, 9),
                new AdminProcessingAttemptOutcomeCount(ProcessingAttemptOutcome.ProviderError, 1),
            ]);

        using var response = await api.GetAsync(
            $"/api/admin/processing-attempts?outcome=providererror&receiptId={receipt.Value}"
            + "&from=2026-09-10&to=2026-09-16&order=oldest&page=2&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(2, body.GetProperty("page").GetInt32());
        Assert.Equal(10, body.GetProperty("pageSize").GetInt32());
        Assert.Equal(1, body.GetProperty("totalCount").GetInt32());

        var row = body.GetProperty("attempts")[0];
        Assert.Equal("ProviderError", row.GetProperty("outcome").GetString());
        Assert.Equal(receipt.Value, row.GetProperty("receiptId").GetGuid());
        Assert.Equal(3000, row.GetProperty("durationMs").GetInt32());
        Assert.Equal("op-1", row.GetProperty("providerOperationId").GetString());

        var summary = body.GetProperty("summary");
        Assert.Equal(10, summary.GetProperty("windowAttempts").GetInt32());
        Assert.Equal(90.0m, summary.GetProperty("successRatePercent").GetDecimal());

        var criteria = api.AdminProcessingAttempts.LastList!;
        Assert.Equal(ProcessingAttemptOutcome.ProviderError, criteria.Outcome);
        Assert.Equal(receipt.Value, criteria.ReceiptId);
        Assert.Equal(new DateTimeOffset(2026, 9, 10, 0, 0, 0, TimeSpan.Zero), criteria.FromUtc);

        Assert.Equal(new DateTimeOffset(2026, 9, 17, 0, 0, 0, TimeSpan.Zero), criteria.ToUtc);
        Assert.Equal(ReceiptListOrder.OldestFirst, criteria.Order);
        Assert.Equal(10, criteria.Skip);
    }

    [Fact]
    public async Task A_query_string_that_is_not_a_processing_log_search_is_rejected()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync("/api/admin/processing-attempts?outcome=exploded");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.AdminProcessingAttempts.LastList);
    }

    [Fact]
    public async Task An_inverted_window_is_a_validation_failure()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync(
            "/api/admin/processing-attempts?from=2026-09-16&to=2026-09-10");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_empty_deployment_is_a_200_with_an_empty_page_and_no_rate()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync("/api/admin/processing-attempts");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Empty(body.GetProperty("attempts").EnumerateArray());
        Assert.Equal(0, body.GetProperty("totalCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("summary").GetProperty("successRatePercent").ValueKind);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var response = await api.GetAsync("/api/admin/processing-attempts");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(api.AdminProcessingAttempts.LastList);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/admin/processing-attempts");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static AdminProcessingAttemptRow Row(ReceiptId receipt, ProcessingAttemptOutcome outcome) => new(
        receipt,
        AttemptNumber: 2,
        outcome,
        StartedAtUtc: Now,
        FinishedAtUtc: Now.AddSeconds(3),
        DurationMs: 3000,
        ProviderOperationId: "op-1",
        ErrorCode: "ProviderError",
        QuotaReservationId: Guid.NewGuid());

    private static async Task<AuthApiHarness> SignedInAsync(string role)
    {
        var api = await AuthApiHarness.StartAsync();

        var email = role == KvittonRoles.Admin ? AdminEmail : UserEmail;

        api.Accounts.Add(email, Password, emailVerified: true, role);

        (await api.LoginAsync(email, Password)).Dispose();

        return api;
    }
}
