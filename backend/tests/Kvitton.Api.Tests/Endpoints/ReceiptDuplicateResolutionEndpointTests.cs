using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ReceiptDuplicateResolutionEndpointTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly DateTimeOffset Uploaded = new(2026, 7, 27, 17, 42, 0, TimeSpan.Zero);

    private Guid _owner;

    [Theory]
    [InlineData("KeptBoth")]
    [InlineData("Discarded")]
    public async Task An_answer_is_accepted_with_no_content(string answer)
    {
        await using var api = await SignedInAsync();

        var (receipt, matched) = Flagged(api);

        using var response = await api.PostAsync(
            Resolve(receipt.Id),
            new { matchedReceiptId = matched.Id.Value, resolution = answer });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(1, api.DuplicateFlags.Resolutions);
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Discarding_deletes_nothing_over_http_either()
    {
        await using var api = await SignedInAsync();

        var (receipt, matched) = Flagged(api);

        using (var answered = await api.PostAsync(
            Resolve(receipt.Id),
            new { matchedReceiptId = matched.Id.Value, resolution = "Discarded" }))
        {
            Assert.Equal(HttpStatusCode.NoContent, answered.StatusCode);
        }

        using var still = await api.GetAsync($"/api/receipts/{receipt.Id.Value}");

        Assert.Equal(HttpStatusCode.OK, still.StatusCode);
        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
        Assert.Equal(ReceiptStatus.NeedsReview, matched.Status);
    }

    [Fact]
    public async Task A_warning_is_read_answered_and_read_back()
    {
        await using var api = await SignedInAsync();

        var (receipt, matched) = Flagged(api);

        using (var before = await api.GetAsync($"/api/receipts/{receipt.Id.Value}"))
        {
            using var body = await AuthApiHarness.ReadJsonAsync(before);

            var duplicate = Assert.Single(
                body.RootElement.GetProperty("duplicates").EnumerateArray().ToArray());

            Assert.Equal(matched.Id.Value, duplicate.GetProperty("matchedReceiptId").GetGuid());
            Assert.Equal("Fuzzy", duplicate.GetProperty("matchKind").GetString());
            Assert.Equal(0.9m, duplicate.GetProperty("score").GetDecimal());
            Assert.Equal("Pending", duplicate.GetProperty("resolution").GetString());

            Assert.Equal(
                System.Text.Json.JsonValueKind.Null,
                duplicate.GetProperty("resolvedAtUtc").ValueKind);
        }

        using (var answered = await api.PostAsync(
            Resolve(receipt.Id),
            new { matchedReceiptId = matched.Id.Value, resolution = "KeptBoth" }))
        {
            Assert.Equal(HttpStatusCode.NoContent, answered.StatusCode);
        }

        using (var after = await api.GetAsync($"/api/receipts/{receipt.Id.Value}"))
        {
            using var body = await AuthApiHarness.ReadJsonAsync(after);

            var duplicate = Assert.Single(
                body.RootElement.GetProperty("duplicates").EnumerateArray().ToArray());

            Assert.Equal("KeptBoth", duplicate.GetProperty("resolution").GetString());
            Assert.NotEqual(
                System.Text.Json.JsonValueKind.Null,
                duplicate.GetProperty("resolvedAtUtc").ValueKind);
        }
    }

    [Fact]
    public async Task The_ordinary_receipt_answers_an_empty_list()
    {
        await using var api = await SignedInAsync();

        var receipt = Reviewed(api);

        using var response = await api.GetAsync($"/api/receipts/{receipt.Id.Value}");
        using var body = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Empty(body.RootElement.GetProperty("duplicates").EnumerateArray());
    }

    [Fact]
    public async Task A_flag_that_was_answered_already_is_a_conflict()
    {
        await using var api = await SignedInAsync();

        var (receipt, matched) = Flagged(api);

        var body = new { matchedReceiptId = matched.Id.Value, resolution = "KeptBoth" };

        using (var first = await api.PostAsync(Resolve(receipt.Id), body))
        {
            Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        }

        using var second = await api.PostAsync(Resolve(receipt.Id), body);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(ReceiptErrors.InvalidState.Code, await AuthApiHarness.ErrorCodeAsync(second));
        Assert.Equal(1, api.DuplicateFlags.Resolutions);
    }

    [Fact]
    public async Task A_pair_that_carries_no_flag_is_not_found()
    {
        await using var api = await SignedInAsync();

        var receipt = Reviewed(api);

        using var response = await api.PostAsync(
            Resolve(receipt.Id),
            new { matchedReceiptId = Guid.NewGuid(), resolution = "KeptBoth" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ReceiptErrors.NotFound.Code, await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Another_account_s_receipt_answers_exactly_as_one_that_does_not_exist()
    {
        await using var api = await SignedInAsync();

        var stranger = Reviewed(api, Guid.NewGuid());
        var matched = Reviewed(api, Guid.NewGuid());

        api.DuplicateFlags.Added.Add(Pending(stranger.Id, matched.Id));

        using var response = await api.PostAsync(
            Resolve(stranger.Id),
            new { matchedReceiptId = matched.Id.Value, resolution = "Discarded" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ReceiptErrors.NotFound.Code, await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.DuplicateFlags.Resolutions);
    }

    [Theory]

    [InlineData("Pending")]

    [InlineData("2")]
    [InlineData("")]
    [InlineData("keepboth")]
    public async Task A_body_that_is_not_one_of_the_two_decisions_is_refused(string resolution)
    {
        await using var api = await SignedInAsync();

        var (receipt, matched) = Flagged(api);

        using var response = await api.PostAsync(
            Resolve(receipt.Id),
            new { matchedReceiptId = matched.Id.Value, resolution });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.DuplicateFlags.Resolutions);
    }

    [Fact]
    public async Task The_decision_is_read_whatever_case_it_arrives_in()
    {
        await using var api = await SignedInAsync();

        var (receipt, matched) = Flagged(api);

        using var response = await api.PostAsync(
            Resolve(receipt.Id),
            new { matchedReceiptId = matched.Id.Value, resolution = "keptBoth" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task A_body_that_names_no_match_is_refused()
    {
        await using var api = await SignedInAsync();

        var (receipt, _) = Flagged(api);

        using var missing = await api.PostAsync(Resolve(receipt.Id), new { resolution = "KeptBoth" });

        using var empty = await api.PostAsync(
            Resolve(receipt.Id),
            new { matchedReceiptId = Guid.Empty, resolution = "KeptBoth" });

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(missing));

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(empty));

        Assert.Equal(0, api.DuplicateFlags.Resolutions);
    }

    [Fact]
    public async Task The_empty_id_the_route_admits_answers_as_a_receipt_nobody_owns()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync(
            $"/api/receipts/{Guid.Empty}/duplicate-resolution",
            new { matchedReceiptId = Guid.NewGuid(), resolution = "KeptBoth" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ReceiptErrors.NotFound.Code, await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_caller_with_no_token_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync(
            Resolve(ReceiptId.New()),
            new { matchedReceiptId = Guid.NewGuid(), resolution = "KeptBoth" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string Resolve(ReceiptId id) =>
        $"/api/receipts/{id.Value}/duplicate-resolution";

    private static NewDuplicateFlag Pending(ReceiptId receiptId, ReceiptId matchedReceiptId) =>
        new(
            receiptId,
            matchedReceiptId,
            DuplicateMatchKind.Fuzzy,
            0.9m,
            Uploaded.AddSeconds(14),
            DuplicateResolution.Pending,
            ResolvedAtUtc: null);

    private (Receipt Receipt, Receipt Matched) Flagged(AuthApiHarness api)
    {
        var matched = Reviewed(api);
        var receipt = Reviewed(api);

        api.DuplicateFlags.Added.Add(Pending(receipt.Id, matched.Id));

        return (receipt, matched);
    }

    private Receipt Reviewed(AuthApiHarness api, Guid? owner = null)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), owner ?? _owner, Uploaded);

        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(11));

        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From("WILLY:S"),
                    0.971m),
                Total = ExtractedField<Money>.Extracted(Money.From(742.50m, "SEK"), 0.99m),
            },
            Uploaded.AddSeconds(12));

        receipt.CompleteExtraction(Uploaded.AddSeconds(13));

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
