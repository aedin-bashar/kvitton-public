using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ReceiptDeletionEndpointTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly DateTimeOffset Uploaded = new(2026, 9, 15, 9, 30, 0, TimeSpan.Zero);

    private Guid _owner;

    [Fact]
    public async Task A_deletion_is_accepted_with_no_content()
    {
        await using var api = await SignedInAsync();

        var receipt = At(api, ReceiptStatus.NeedsReview);

        using var response = await api.DeleteAsync(Route(receipt.Id));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotNull(receipt.DeletedAtUtc);
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public async Task A_receipt_can_be_deleted_from_any_status(ReceiptStatus status)
    {
        await using var api = await SignedInAsync();

        var receipt = At(api, status);

        using var response = await api.DeleteAsync(Route(receipt.Id));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotNull(receipt.DeletedAtUtc);
        Assert.Equal(status, receipt.Status);
    }

    [Fact]
    public async Task A_receipt_that_is_not_the_caller_s_is_not_found()
    {
        await using var api = await SignedInAsync();

        using var response = await api.DeleteAsync(Route(ReceiptId.New()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ReceiptErrors.NotFound.Code, await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Another_account_s_receipt_answers_exactly_as_one_that_does_not_exist()
    {
        await using var api = await SignedInAsync();

        var stranger = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), Uploaded);
        api.Receipts.Add(stranger);

        using var response = await api.DeleteAsync(Route(stranger.Id));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ReceiptErrors.NotFound.Code, await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(stranger.DeletedAtUtc);
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task The_empty_id_the_route_admits_answers_as_a_receipt_nobody_owns()
    {
        await using var api = await SignedInAsync();

        using var response = await api.DeleteAsync($"/api/receipts/{Guid.Empty}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ReceiptErrors.NotFound.Code, await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_caller_with_no_token_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.DeleteAsync(Route(ReceiptId.New()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string Route(ReceiptId id) => $"/api/receipts/{id.Value}";

    private Receipt At(AuthApiHarness api, ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), _owner, Uploaded);

        if (status is ReceiptStatus.Uploaded)
        {
            api.Receipts.Add(receipt);
            return receipt;
        }

        receipt.Queue(Uploaded.AddSeconds(1));

        if (status is ReceiptStatus.Queued)
        {
            api.Receipts.Add(receipt);
            return receipt;
        }

        receipt.BeginProcessing(Uploaded.AddSeconds(11));

        if (status is ReceiptStatus.Processing)
        {
            api.Receipts.Add(receipt);
            return receipt;
        }

        if (status is ReceiptStatus.Failed)
        {
            receipt.Fail(ReceiptFailureReason.ProviderError, Uploaded.AddSeconds(14));
            api.Receipts.Add(receipt);
            return receipt;
        }

        receipt.CompleteExtraction(Uploaded.AddSeconds(14));

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(Uploaded.AddMinutes(3));
        }

        api.Receipts.Add(receipt);
        return receipt;
    }

    private async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        _owner = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User).Id;

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
