using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ReceiptReanalysisEndpointTests
{
    [Fact]
    public async Task An_owned_eligible_receipt_queues_once_and_other_owners_remain_hidden()
    {
        await using var api = await AuthApiHarness.StartAsync(("Tests:EnableReanalysis", "true"));
        var owner = api.Accounts.Add("reanalyze@example.test", "Str0ngPassword", true, KvittonRoles.User).Id;
        (await api.LoginAsync("reanalyze@example.test", "Str0ngPassword")).Dispose();
        var now = DateTimeOffset.UtcNow;
        var receipt = Receipt.Upload(ReceiptId.New(), owner, now);
        receipt.Queue(now);
        receipt.BeginProcessing(now);
        receipt.RecordExtraction(new ReceiptReading(), now);
        receipt.RecordAnalysisMetadata(0, false, now);
        receipt.CompleteExtraction(now);
        api.Receipts.Add(receipt);
        using var first = await api.PostAsync($"/api/receipts/{receipt.Id}/reanalyze");
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        using var second = await api.PostAsync($"/api/receipts/{receipt.Id}/reanalyze");
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(1, api.UnitOfWork.Saves);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
        var foreign = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), now);
        api.Receipts.Add(foreign);
        using var other = await api.PostAsync($"/api/receipts/{foreign.Id}/reanalyze");
        using var absent = await api.PostAsync($"/api/receipts/{Guid.NewGuid()}/reanalyze");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
    }
}
