using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ReceiptCorrectionEndpointTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly DateTimeOffset Uploaded = new(2026, 7, 25, 9, 30, 0, TimeSpan.Zero);

    private Guid _owner;

    [Fact]
    public async Task A_correction_is_accepted_with_no_content()
    {
        await using var api = await SignedInAsync();

        var receipt = InReview(api);

        using var response = await api.PutAsync(Route(receipt.Id), new
        {
            merchant = "Willys Katrinelund",
            transactionDate = "2026-07-25",
            transactionTime = "11:16:00",
            currencyCode = "SEK",
            total = 53.41m,
            totalTax = 3.03m,
            items = new[] { new { description = "BANAN", quantity = 1.24m, totalPrice = 14.90m } },
        });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task The_body_reaches_the_receipt_as_domain_values()
    {
        await using var api = await SignedInAsync();

        var receipt = InReview(api);

        using var response = await api.PutAsync(Route(receipt.Id), new
        {
            merchant = "Willys Katrinelund",
            transactionDate = "2026-07-25",
            transactionTime = "11:16:00",
            currencyCode = "sek",
            total = 53.41m,
            items = new[]
            {
                new { description = "BANAN", quantity = 1.24m, totalPrice = 14.90m, vatRate = 12.00m },
            },
        });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.Equal("Willys Katrinelund", receipt.Merchant!.Value.Value);
        Assert.Equal(new DateOnly(2026, 7, 25), receipt.TransactionDate!.Value);
        Assert.Equal(new TimeOnly(11, 16), receipt.TransactionTime!.Value);

        Assert.Equal(Money.From(53.41m, "SEK"), receipt.Total!.Value);

        var line = Assert.Single(receipt.Items);

        Assert.Equal("BANAN", line.Description);
        Assert.Equal(12.00m, line.VatRate);
    }

    [Fact]
    public async Task A_corrected_merchant_reaches_the_directory()
    {
        await using var api = await SignedInAsync();

        var receipt = InReview(api);

        using var response = await api.PutAsync(Route(receipt.Id), new
        {
            merchant = "ICA Maxi",
            currencyCode = "SEK",
            total = 53.41m,
        });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var merchant = Assert.Single(api.Merchants.Added);

        Assert.Equal("ICA Maxi", merchant.CanonicalName);
        Assert.Equal(merchant.Id, receipt.MerchantId);
    }

    [Fact]
    public async Task A_line_the_receipt_already_has_keeps_its_identity()
    {
        await using var api = await SignedInAsync();

        var receipt = InReview(api);
        var existing = receipt.Items[0];

        using var response = await api.PutAsync(Route(receipt.Id), new
        {
            currencyCode = "SEK",
            total = 53.41m,
            items = new[] { new { id = existing.Id, description = "BANAN EKO" } },
        });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var line = Assert.Single(receipt.Items);

        Assert.Equal(existing.Id, line.Id);
        Assert.Equal("BANAN EKO", line.Description);
        Assert.True(line.WasUserCorrected);
    }

    [Fact]
    public async Task An_empty_body_is_a_receipt_with_nothing_on_it()
    {
        await using var api = await SignedInAsync();

        var receipt = InReview(api);

        using var response = await api.PutAsync(Route(receipt.Id), new { });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(receipt.Merchant);
        Assert.Empty(receipt.Items);
    }

    [Fact]
    public async Task A_receipt_that_is_not_the_caller_s_is_not_found()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PutAsync(Route(ReceiptId.New()), new { });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ReceiptErrors.NotFound.Code, await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task The_empty_id_the_route_admits_answers_as_a_receipt_nobody_owns()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PutAsync(
            $"/api/receipts/{Guid.Empty}/extracted-data",
            new { });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ReceiptErrors.NotFound.Code, await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Theory]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.Failed)]
    public async Task A_receipt_that_is_not_open_for_review_is_a_conflict(ReceiptStatus status)
    {
        await using var api = await SignedInAsync();

        var receipt = At(api, status);

        using var response = await api.PutAsync(Route(receipt.Id), new { });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ReceiptErrors.InvalidState.Code, await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_line_id_the_receipt_does_not_have_is_the_same_conflict()
    {
        await using var api = await SignedInAsync();

        var receipt = InReview(api);

        using var response = await api.PutAsync(Route(receipt.Id), new
        {
            items = new[] { new { id = Guid.NewGuid(), description = "BANAN" } },
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ReceiptErrors.InvalidState.Code, await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_amount_with_no_currency_is_refused_before_it_reaches_the_aggregate()
    {
        await using var api = await SignedInAsync();

        var receipt = InReview(api);

        using var response = await api.PutAsync(Route(receipt.Id), new { total = 53.41m });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_line_with_no_description_is_refused()
    {
        await using var api = await SignedInAsync();

        var receipt = InReview(api);

        using var response = await api.PutAsync(Route(receipt.Id), new
        {
            items = new[] { new { quantity = 2m } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Theory]
    [InlineData("{\"currencyCode\":\"kronor\",\"total\":53.41}")]
    [InlineData("{\"merchant\":\"***\"}")]
    [InlineData("{\"items\":[{\"description\":\"BANAN\",\"quantity\":1.2345}]}")]
    [InlineData("{\"items\":[{\"description\":\"BANAN\",\"totalPrice\":14.905}]}")]
    [InlineData("{\"items\":[{\"description\":\"BANAN\",\"vatRate\":-25}]}")]
    public async Task A_value_no_domain_type_accepts_is_refused_while_the_body_is_being_read(
        string body)
    {
        await using var api = await SignedInAsync();

        var receipt = InReview(api);

        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Put, Route(receipt.Id))
        {
            Content = content,
        };

        using var response = await api.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task More_lines_than_the_bound_allows_is_refused()
    {
        await using var api = await SignedInAsync();

        var receipt = InReview(api);

        using var response = await api.PutAsync(Route(receipt.Id), new
        {
            items = Enumerable
                .Range(0, UpdateReceiptData.MaxItems + 1)
                .Select(i => new { description = $"Rad {i}" })
                .ToArray(),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_caller_with_no_token_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PutAsync(Route(ReceiptId.New()), new { });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string Route(ReceiptId id) => $"/api/receipts/{id.Value}/extracted-data";

    private Receipt InReview(AuthApiHarness api) => At(api, ReceiptStatus.NeedsReview);

    private Receipt At(AuthApiHarness api, ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), _owner, Uploaded);

        receipt.Queue(Uploaded.AddSeconds(1));

        if (status is not ReceiptStatus.Queued)
        {
            receipt.BeginProcessing(Uploaded.AddSeconds(11));

            receipt.RecordExtraction(
                new ReceiptReading
                {
                    Merchant = ExtractedField<MerchantName>.Extracted(
                        MerchantName.From("WILLY:S"),
                        0.971m),
                    Items = [new(ReceiptItemValues.From("BANAN", totalPrice: 14.90m), 0.94m)],
                },
                Uploaded.AddSeconds(12));
        }

        switch (status)
        {
            case ReceiptStatus.Failed:
                receipt.Fail(ReceiptFailureReason.ProviderError, Uploaded.AddSeconds(14));
                break;

            case ReceiptStatus.NeedsReview:
            case ReceiptStatus.Confirmed:
                receipt.CompleteExtraction(Uploaded.AddSeconds(14));

                if (status is ReceiptStatus.Confirmed)
                {
                    receipt.Confirm(Uploaded.AddMinutes(3));
                }

                break;

            default:
                break;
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
