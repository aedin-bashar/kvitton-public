using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminReceiptEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_admin_gets_a_page_and_the_filter_is_carried_through()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var owner = Guid.NewGuid();
        api.AdminReceipts.Page = new AdminReceiptPage([Row(owner, ReceiptStatus.Failed)], 1);

        using var response = await api.GetAsync(
            $"/api/admin/receipts?status=Failed&userId={owner}&order=oldest&page=2&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(2, body.GetProperty("page").GetInt32());
        Assert.Equal(10, body.GetProperty("pageSize").GetInt32());
        Assert.Equal(1, body.GetProperty("totalCount").GetInt32());

        var row = body.GetProperty("receipts")[0];
        Assert.Equal("Failed", row.GetProperty("status").GetString());
        Assert.Equal(owner, row.GetProperty("userId").GetGuid());
        Assert.Equal("Ica Maxi", row.GetProperty("merchantName").GetString());

        var criteria = api.AdminReceipts.LastList!;
        Assert.Equal(ReceiptStatus.Failed, criteria.Status);
        Assert.Equal(owner, criteria.UserId);
        Assert.Equal(ReceiptListOrder.OldestFirst, criteria.Order);
        Assert.Equal(10, criteria.Skip);
    }

    [Fact]
    public async Task A_query_string_that_is_not_a_receipt_search_is_rejected()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync("/api/admin/receipts?status=99");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.AdminReceipts.LastList);
    }

    [Fact]
    public async Task An_admin_requeues_a_failed_receipt_and_the_audit_row_is_staged()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var receipt = api.AdminReceiptStore.Seed(Failed());

        using var response = await api.PostAsync($"/api/admin/receipts/{receipt.Id.Value}/requeue");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.receipt.requeued", entry.Action);
        Assert.Equal(receipt.Id.ToString(), entry.TargetId);
        Assert.Equal(AdminEmail, entry.ActorEmail);
        Assert.Equal(AuthApiHarness.CallerAddress, entry.IpAddress);
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Requeueing_an_id_that_names_no_receipt_is_admin_receipt_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PostAsync($"/api/admin/receipts/{Guid.NewGuid()}/requeue");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.receipt_not_found", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task The_empty_guid_is_the_same_not_found_without_a_dispatch()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PostAsync(
            $"/api/admin/receipts/{Guid.Empty}/requeue");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.receipt_not_found", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AdminReceiptStore.Reads);
    }

    [Fact]
    public async Task Requeueing_a_receipt_that_is_not_failed_or_waiting_is_a_conflict()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var receipt = api.AdminReceiptStore.Seed(Confirmed());

        using var response = await api.PostAsync($"/api/admin/receipts/{receipt.Id.Value}/requeue");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("receipt.invalid_state", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(ReceiptStatus.Confirmed, receipt.Status);
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_from_both_routes()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var listResponse = await api.GetAsync("/api/admin/receipts");
        using var requeueResponse = await api.PostAsync(
            $"/api/admin/receipts/{Guid.NewGuid()}/requeue");

        Assert.Equal(HttpStatusCode.Forbidden, listResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, requeueResponse.StatusCode);
        Assert.Null(api.AdminReceipts.LastList);
        Assert.Empty(api.AdminReceiptStore.Reads);
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/admin/receipts");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static AdminReceiptRow Row(Guid owner, ReceiptStatus status) => new(
        ReceiptId.New(),
        owner,
        "vanlig@example.com",
        status,
        WaitingReason: null,
        FailureReason: status is ReceiptStatus.Failed ? ReceiptFailureReason.ProviderError : null,
        NextAutomaticRetryAtUtc: null,
        LastProcessingAttemptAtUtc: Now,
        ProcessingAttemptCount: 1,
        MerchantName: "Ica Maxi",
        TotalAmount: 249.50m,
        CurrencyCode: "SEK",
        TransactionDate: new DateOnly(2026, 9, 15),
        UploadedAtUtc: Now,
        UpdatedAtUtc: Now);

    private static Receipt Failed()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), Now);

        receipt.Queue(Now);
        receipt.BeginProcessing(Now);
        receipt.Fail(ReceiptFailureReason.ProviderError, Now);

        return receipt;
    }

    private static Receipt Confirmed()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), Now);

        receipt.Queue(Now);
        receipt.BeginProcessing(Now);
        receipt.CompleteExtraction(Now);
        receipt.Confirm(Now);

        return receipt;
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
