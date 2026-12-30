using System.Net;
using System.Text.Json;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ReceiptQueryEndpointTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";

    private const string List = "/api/receipts";

    private static readonly DateTimeOffset Uploaded = new(2026, 8, 4, 9, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("merchant-asc", ReceiptListOrder.MerchantAscending)]
    [InlineData("merchant-desc", ReceiptListOrder.MerchantDescending)]
    [InlineData("amount-asc", ReceiptListOrder.AmountAscending)]
    [InlineData("amount-desc", ReceiptListOrder.AmountDescending)]
    [InlineData("currency-asc", ReceiptListOrder.CurrencyAscending)]
    [InlineData("currency-desc", ReceiptListOrder.CurrencyDescending)]
    [InlineData("address-asc", ReceiptListOrder.AddressAscending)]
    [InlineData("address-desc", ReceiptListOrder.AddressDescending)]
    [InlineData("purchaseDate-asc", ReceiptListOrder.PurchaseDateAscending)]
    [InlineData("purchaseDate-desc", ReceiptListOrder.PurchaseDateDescending)]
    [InlineData("status-asc", ReceiptListOrder.StatusAscending)]
    [InlineData("status-desc", ReceiptListOrder.StatusDescending)]
    public async Task Table_ordering_is_allowlisted_and_forwarded(string token, ReceiptListOrder expected)
    {
        await using var api = await SignedInAsync();
        using var response = await api.GetAsync($"{List}?order={token}&page=2");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, Assert.NotNull(api.Receipts.LastList).Order);
        Assert.Equal(25, api.Receipts.LastList!.Value.Skip);
    }

    [Fact]
    public async Task The_list_includes_extracted_shop_and_total_before_confirmation()
    {
        await using var api = await SignedInAsync();
        api.Receipts.Page = new ReceiptListPage(
            [new ReceiptListItem(ReceiptId.New(), ReceiptStatus.NeedsReview, null, null, null,
                Uploaded, "Orient Food", 174m, "SEK", "Grangesbergsgatan 5, Malmo", new DateOnly(2026, 9, 13), new TimeOnly(10, 7, 46))], 1);

        using var response = await api.GetAsync(List);
        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var row = document.RootElement.GetProperty("items")[0];
        Assert.Equal("Orient Food", row.GetProperty("merchantName").GetString());
        Assert.Equal(174m, row.GetProperty("totalAmount").GetDecimal());
        Assert.Equal("SEK", row.GetProperty("currencyCode").GetString());
        Assert.Equal("Grangesbergsgatan 5, Malmo", row.GetProperty("merchantAddress").GetString());
        Assert.Equal("2026-09-13", row.GetProperty("purchaseDate").GetString());
        Assert.Equal("10:07:46", row.GetProperty("purchaseTime").GetString());
    }

    [Fact]
    public async Task A_page_of_receipts_comes_back_as_rows()
    {
        await using var api = await SignedInAsync();

        var first = ReceiptId.New();
        var second = ReceiptId.New();

        api.Receipts.Page = new ReceiptListPage(
            [
                Row(first, ReceiptStatus.NeedsReview, Uploaded),
                Row(second, ReceiptStatus.Confirmed, Uploaded.AddMinutes(-5)),
            ],
            TotalCount: 2);

        using var response = await api.GetAsync(List);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var items = document.RootElement.GetProperty("items");

        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal(first.Value, items[0].GetProperty("id").GetGuid());
        Assert.Equal(Uploaded, items[0].GetProperty("uploadedAtUtc").GetDateTimeOffset());

        Assert.Equal(nameof(ReceiptStatus.NeedsReview), items[0].GetProperty("status").GetString());
        Assert.Equal(nameof(ReceiptStatus.Confirmed), items[1].GetProperty("status").GetString());
    }

    [Fact]
    public async Task The_page_says_which_page_it_is_and_how_many_receipts_there_are()
    {
        await using var api = await SignedInAsync();

        api.Receipts.Page = new ReceiptListPage(
            [Row(ReceiptId.New(), ReceiptStatus.Queued, Uploaded)],
            TotalCount: 87);

        using var response = await api.GetAsync($"{List}?page=3&pageSize=10");

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(3, document.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(10, document.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(87, document.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task A_waiting_row_carries_why_it_is_waiting_and_when_it_will_be_looked_at()
    {
        await using var api = await SignedInAsync();

        var retryAt = Uploaded.AddDays(20);

        api.Receipts.Page = new ReceiptListPage(
            [
                new ReceiptListItem(
                    ReceiptId.New(),
                    ReceiptStatus.WaitingForQuota,
                    ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                    FailureReason: null,
                    retryAt,
                    Uploaded),
            ],
            TotalCount: 1);

        using var response = await api.GetAsync(List);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var row = document.RootElement.GetProperty("items")[0];

        Assert.Equal(
            nameof(ReceiptWaitingReason.MonthlyFreeQuotaExhausted),
            row.GetProperty("waitingReason").GetString());

        Assert.Equal(retryAt, row.GetProperty("nextAutomaticRetryAtUtc").GetDateTimeOffset());

        Assert.Equal(JsonValueKind.Null, row.GetProperty("failureReason").ValueKind);
    }

    [Fact]
    public async Task The_list_is_read_for_the_caller_in_the_token()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var account = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        (await api.GetAsync(List)).Dispose();

        Assert.Equal(account.Id, Assert.NotNull(api.Receipts.LastList).UserId);
    }

    [Fact]
    public async Task An_unadorned_request_is_the_newest_first_page_of_every_status()
    {
        await using var api = await SignedInAsync();

        (await api.GetAsync(List)).Dispose();

        var asked = Assert.NotNull(api.Receipts.LastList);

        Assert.Null(asked.Status);
        Assert.Equal(ReceiptListOrder.NewestFirst, asked.Order);
        Assert.Equal(0, asked.Skip);
        Assert.Equal(ListReceipts.DefaultPageSize, asked.Take);
    }

    [Fact]
    public async Task A_page_number_reaches_the_query_as_an_offset()
    {
        await using var api = await SignedInAsync();

        (await api.GetAsync($"{List}?page=4&pageSize=10")).Dispose();

        var asked = Assert.NotNull(api.Receipts.LastList);

        Assert.Equal(30, asked.Skip);
        Assert.Equal(10, asked.Take);
    }

    [Theory]
    [InlineData("NeedsReview", ReceiptStatus.NeedsReview)]
    [InlineData("needsreview", ReceiptStatus.NeedsReview)]
    [InlineData("WAITINGFORQUOTA", ReceiptStatus.WaitingForQuota)]
    public async Task A_status_name_narrows_the_list_whatever_case_it_is_written_in(
        string sent,
        ReceiptStatus expected)
    {
        await using var api = await SignedInAsync();

        (await api.GetAsync($"{List}?status={sent}")).Dispose();

        Assert.Equal(expected, Assert.NotNull(api.Receipts.LastList).Status);
    }

    [Theory]
    [InlineData("oldest", ReceiptListOrder.OldestFirst)]
    [InlineData("newest", ReceiptListOrder.NewestFirst)]
    [InlineData("Oldest", ReceiptListOrder.OldestFirst)]
    public async Task The_ordering_reaches_the_query(string sent, ReceiptListOrder expected)
    {
        await using var api = await SignedInAsync();

        (await api.GetAsync($"{List}?order={sent}")).Dispose();

        Assert.Equal(expected, Assert.NotNull(api.Receipts.LastList).Order);
    }

    [Fact]
    public async Task A_category_id_narrows_the_list_to_that_category()
    {
        await using var api = await SignedInAsync();

        var groceries = Guid.NewGuid();

        (await api.GetAsync($"{List}?category={groceries}")).Dispose();

        var asked = Assert.NotNull(api.Receipts.LastList).Category;

        Assert.Equal(ReceiptCategoryFilterKind.Specific, asked.Kind);
        Assert.Equal(groceries, asked.CategoryId?.Value);
    }

    [Fact]
    public async Task A_merchant_id_narrows_the_list_to_that_merchant()
    {
        await using var api = await SignedInAsync();

        var dressmann = Guid.NewGuid();

        (await api.GetAsync($"{List}?merchant={dressmann}")).Dispose();

        Assert.NotNull(api.Receipts.LastList);
        Assert.Equal(dressmann, api.Receipts.LastListMerchant?.Value);
    }

    [Fact]
    public async Task No_merchant_means_every_merchant()
    {
        await using var api = await SignedInAsync();

        (await api.GetAsync(List)).Dispose();

        Assert.NotNull(api.Receipts.LastList);
        Assert.Null(api.Receipts.LastListMerchant);
    }

    [Theory]
    [InlineData("dressmann")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task A_merchant_that_is_not_an_id_is_refused(string merchant)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"{List}?merchant={merchant}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.Receipts.LastList);
    }

    [Fact]
    public async Task A_search_term_narrows_the_list_and_carries_its_amount_window()
    {
        await using var api = await SignedInAsync();

        (await api.GetAsync($"{List}?q=%20dress%20")).Dispose();

        var search = Assert.IsType<ReceiptTextSearch>(api.Receipts.LastListSearch);
        Assert.Equal("dress", search.Term);
        Assert.Null(search.MinTotal);

        (await api.GetAsync($"{List}?q=742")).Dispose();

        search = Assert.IsType<ReceiptTextSearch>(api.Receipts.LastListSearch);
        Assert.Equal(742m, search.MinTotal);
        Assert.Equal(743m, search.MaxTotal);
    }

    [Fact]
    public async Task A_blank_search_term_lists_everything()
    {
        await using var api = await SignedInAsync();

        (await api.GetAsync($"{List}?q=")).Dispose();

        Assert.NotNull(api.Receipts.LastList);
        Assert.Null(api.Receipts.LastListSearch);
    }

    [Fact]
    public async Task A_one_character_search_term_is_refused()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"{List}?q=d");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.Receipts.LastList);
    }

    [Fact]
    public async Task The_word_none_narrows_the_list_to_the_uncategorised_receipts()
    {
        await using var api = await SignedInAsync();

        (await api.GetAsync($"{List}?category=none")).Dispose();

        Assert.Equal(
            ReceiptCategoryFilterKind.Uncategorised,
            Assert.NotNull(api.Receipts.LastList).Category.Kind);
    }

    [Theory]
    [InlineData("5")]
    [InlineData("99")]
    [InlineData("-1")]
    [InlineData("Sparat")]
    [InlineData("needs review")]
    public async Task A_status_that_is_not_one_of_the_names_is_refused(string status)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"{List}?status={status}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));

        Assert.Null(api.Receipts.LastList);
    }

    [Theory]
    [InlineData("livsmedel")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("5")]
    public async Task A_category_that_is_neither_none_nor_an_id_is_refused(string category)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"{List}?category={category}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.Receipts.LastList);
    }

    [Theory]
    [InlineData("sideways")]
    [InlineData("asc")]
    [InlineData("0")]
    public async Task An_ordering_that_is_neither_newest_nor_oldest_is_refused(string order)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"{List}?order={order}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.Receipts.LastList);
    }

    [Theory]
    [InlineData("page=abc")]
    [InlineData("pageSize=lots")]
    [InlineData("page=1.5")]
    [InlineData("pageSize=99999999999999999999")]
    public async Task A_page_that_is_not_a_whole_number_is_refused_with_an_error_code(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"{List}?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.Receipts.LastList);
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("page=-1")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    public async Task A_page_outside_the_bounds_is_refused(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"{List}?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));

        Assert.Null(api.Receipts.LastList);
    }

    [Fact]
    public async Task Empty_parameters_mean_the_same_as_absent_ones()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"{List}?status=&order=&category=&page=&pageSize=");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var asked = Assert.NotNull(api.Receipts.LastList);

        Assert.Null(asked.Status);
        Assert.Equal(ReceiptCategoryFilterKind.Any, asked.Category.Kind);
        Assert.Equal(ReceiptListOrder.NewestFirst, asked.Order);
        Assert.Equal(0, asked.Skip);
        Assert.Equal(ListReceipts.DefaultPageSize, asked.Take);
    }

    [Fact]
    public async Task The_largest_allowed_page_is_served()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"{List}?pageSize={ListReceipts.MaxPageSize}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ListReceipts.MaxPageSize, Assert.NotNull(api.Receipts.LastList).Take);
    }

    [Fact]
    public async Task A_receipt_the_caller_owns_comes_back()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var account = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        var receipt = Receipt.Upload(ReceiptId.New(), account.Id, Uploaded);

        receipt.Queue(Uploaded.AddSeconds(1));

        api.Receipts.Add(receipt);

        using var response = await api.GetAsync($"{List}/{receipt.Id.Value}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(receipt.Id.Value, document.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(nameof(ReceiptStatus.Queued), document.RootElement.GetProperty("status").GetString());
        Assert.Equal(Uploaded, document.RootElement.GetProperty("uploadedAtUtc").GetDateTimeOffset());

        Assert.Equal(
            Uploaded.AddSeconds(1),
            document.RootElement.GetProperty("updatedAtUtc").GetDateTimeOffset());

        Assert.False(document.RootElement.TryGetProperty("processingAttemptCount", out _));
    }

    [Fact]
    public async Task The_detail_carries_each_field_as_a_value_a_confidence_and_the_text_it_was_read_from()
    {
        await using var api = await SignedInAsync();

        var receipt = Read(api);

        using var response = await api.GetAsync($"{List}/{receipt.Id.Value}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var merchant = document.RootElement.GetProperty("merchant");

        Assert.Equal("WILLY:S", merchant.GetProperty("value").GetString());
        Assert.Equal(0.971m, merchant.GetProperty("confidence").GetDecimal());
        Assert.Equal("WILLY:S KATRINELUND", merchant.GetProperty("originalText").GetString());
        Assert.False(merchant.GetProperty("wasUserCorrected").GetBoolean());

        Assert.False(merchant.TryGetProperty("normalisedKey", out _));

        Assert.Equal(
            "2026-07-25",
            document.RootElement.GetProperty("transactionDate").GetProperty("value").GetString());

        Assert.Equal(
            "11:16:00",
            document.RootElement.GetProperty("transactionTime").GetProperty("value").GetString());

        var total = document.RootElement.GetProperty("total");

        Assert.Equal(53.41m, total.GetProperty("value").GetDecimal());
        Assert.Equal(0.979m, total.GetProperty("confidence").GetDecimal());
        Assert.Equal("53,41", total.GetProperty("originalText").GetString());

        Assert.Equal(
            3.03m,
            document.RootElement.GetProperty("totalTax").GetProperty("value").GetDecimal());

        Assert.Equal("SEK", document.RootElement.GetProperty("currencyCode").GetString());
        Assert.False(total.TryGetProperty("currencyCode", out _));
    }

    [Fact]
    public async Task A_field_the_receipt_does_not_have_is_null_rather_than_an_empty_field()
    {
        await using var api = await SignedInAsync();

        var receipt = Read(api);

        using var response = await api.GetAsync($"{List}/{receipt.Id.Value}");

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("subtotal").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("tip").ValueKind);
    }

    [Fact]
    public async Task The_detail_says_whether_the_amounts_add_up()
    {
        await using var api = await SignedInAsync();

        var receipt = Read(api);

        using var before = await api.GetAsync($"{List}/{receipt.Id.Value}");

        using var unread = await AuthApiHarness.ReadJsonAsync(before);

        var nothingToCheck = unread.RootElement.GetProperty("totalsCheck");

        Assert.Equal(
            nameof(TotalsCheckStatus.NotCheckable),
            nothingToCheck.GetProperty("status").GetString());

        Assert.Equal(JsonValueKind.Null, nothingToCheck.GetProperty("expectedTotal").ValueKind);
        Assert.Equal(JsonValueKind.Null, nothingToCheck.GetProperty("difference").ValueKind);

        receipt.CompleteExtraction(Uploaded.AddSeconds(4));
        receipt.UpdateExtractedData(
            new ReceiptCorrections
            {
                CurrencyCode = "SEK",
                Subtotal = 50.38m,
                TotalTax = 3.03m,
                Total = 60.00m,
            },
            Uploaded.AddMinutes(5));

        using var after = await api.GetAsync($"{List}/{receipt.Id.Value}");

        using var corrected = await AuthApiHarness.ReadJsonAsync(after);

        var check = corrected.RootElement.GetProperty("totalsCheck");

        Assert.Equal(
            nameof(TotalsCheckStatus.Inconsistent),
            check.GetProperty("status").GetString());

        Assert.Equal(53.41m, check.GetProperty("expectedTotal").GetDecimal());
        Assert.Equal(6.59m, check.GetProperty("difference").GetDecimal());

        Assert.False(check.TryGetProperty("currencyCode", out _));
    }

    [Fact]
    public async Task A_receipt_nothing_has_read_answers_no_fields_and_no_lines()
    {
        await using var api = await SignedInAsync();

        var receipt = Receipt.Upload(ReceiptId.New(), api.Accounts.Find(Email)!.Id, Uploaded);

        api.Receipts.Add(receipt);

        using var response = await api.GetAsync($"{List}/{receipt.Id.Value}");

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("merchant").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("total").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("currencyCode").ValueKind);
        Assert.Equal(0, document.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task The_lines_carry_the_ids_a_correction_names_them_by()
    {
        await using var api = await SignedInAsync();

        var receipt = Read(api);

        using var response = await api.GetAsync($"{List}/{receipt.Id.Value}");

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var items = document.RootElement.GetProperty("items");

        Assert.Equal(2, items.GetArrayLength());

        Assert.Equal(receipt.Items[0].Id, items[0].GetProperty("id").GetGuid());
        Assert.Equal("BANAN", items[0].GetProperty("description").GetString());
        Assert.Equal(14.90m, items[0].GetProperty("totalPrice").GetDecimal());
        Assert.Equal(0.94m, items[0].GetProperty("confidence").GetDecimal());
        Assert.Equal(0, items[0].GetProperty("sortOrder").GetInt32());
        Assert.False(items[0].GetProperty("wasUserCorrected").GetBoolean());

        Assert.Equal("MJÖLK 1L", items[1].GetProperty("description").GetString());
        Assert.Equal(1, items[1].GetProperty("sortOrder").GetInt32());
    }

    [Fact]
    public async Task What_this_route_answers_goes_back_to_the_correction_route_unchanged()
    {
        await using var api = await SignedInAsync();

        var receipt = Read(api);

        receipt.CompleteExtraction(Uploaded.AddSeconds(14));

        using var read = await api.GetAsync($"{List}/{receipt.Id.Value}");

        using var before = await AuthApiHarness.ReadJsonAsync(read);

        var root = before.RootElement;

        using var correction = await api.PutAsync(
            $"{List}/{receipt.Id.Value}/extracted-data",
            new
            {
                merchant = root.GetProperty("merchant").GetProperty("value").GetString(),
                transactionDate = root.GetProperty("transactionDate").GetProperty("value").GetString(),
                transactionTime = root.GetProperty("transactionTime").GetProperty("value").GetString(),
                currencyCode = root.GetProperty("currencyCode").GetString(),
                totalTax = root.GetProperty("totalTax").GetProperty("value").GetDecimal(),
                total = root.GetProperty("total").GetProperty("value").GetDecimal(),
                items = root.GetProperty("items").EnumerateArray().Select(item => new
                {
                    id = item.GetProperty("id").GetGuid(),
                    description = item.GetProperty("description").GetString(),
                    totalPrice = item.GetProperty("totalPrice").GetDecimal(),
                    vatRate = item.GetProperty("vatRate").GetDecimal(),
                }).ToArray(),
            });

        Assert.Equal(HttpStatusCode.NoContent, correction.StatusCode);

        using var reread = await api.GetAsync($"{List}/{receipt.Id.Value}");

        using var after = await AuthApiHarness.ReadJsonAsync(reread);

        Assert.False(
            after.RootElement.GetProperty("merchant").GetProperty("wasUserCorrected").GetBoolean());

        Assert.False(
            after.RootElement.GetProperty("total").GetProperty("wasUserCorrected").GetBoolean());

        var lines = after.RootElement.GetProperty("items");

        Assert.Equal(2, lines.GetArrayLength());
        Assert.Equal(receipt.Items[0].Id, lines[0].GetProperty("id").GetGuid());
        Assert.False(lines[0].GetProperty("wasUserCorrected").GetBoolean());

        Assert.Equal(
            0.971m,
            after.RootElement.GetProperty("merchant").GetProperty("confidence").GetDecimal());

        Assert.Equal(0.94m, lines[0].GetProperty("confidence").GetDecimal());
    }

    [Fact]
    public async Task A_field_the_user_changed_comes_back_saying_so()
    {
        await using var api = await SignedInAsync();

        var receipt = Read(api);

        receipt.CompleteExtraction(Uploaded.AddSeconds(14));

        using var correction = await api.PutAsync(
            $"{List}/{receipt.Id.Value}/extracted-data",
            new { merchant = "Willys Katrinelund", currencyCode = "SEK", total = 53.41m });

        Assert.Equal(HttpStatusCode.NoContent, correction.StatusCode);

        using var response = await api.GetAsync($"{List}/{receipt.Id.Value}");

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var merchant = document.RootElement.GetProperty("merchant");

        Assert.Equal("Willys Katrinelund", merchant.GetProperty("value").GetString());
        Assert.True(merchant.GetProperty("wasUserCorrected").GetBoolean());
        Assert.Equal(0.971m, merchant.GetProperty("confidence").GetDecimal());
        Assert.Equal("WILLY:S KATRINELUND", merchant.GetProperty("originalText").GetString());

        Assert.False(
            document.RootElement.GetProperty("total").GetProperty("wasUserCorrected").GetBoolean());

        Assert.Equal(0, document.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task The_resolved_merchant_address_is_returned_in_receipt_details()
    {
        await using var api = await SignedInAsync();
        var receipt = Read(api);
        var merchant = Kvitton.Domain.Merchants.Merchant.FirstSeen(MerchantName.From("WILLY:S"), Uploaded);
        merchant.DescribeAddress("Testgatan 2", "123 45", "Teststad", null);
        api.Merchants.Add(merchant);
        receipt.FileUnder(merchant, Uploaded.AddSeconds(5));
        using var response = await api.GetAsync($"{List}/{receipt.Id.Value}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("Testgatan 2, 123 45, Teststad", document.RootElement.GetProperty("merchantAddress").GetString());
    }

    private static Receipt Read(AuthApiHarness api)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), api.Accounts.Find(Email)!.Id, Uploaded);

        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(11));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From("WILLY:S"),
                    0.971m,
                    "WILLY:S KATRINELUND"),
                TransactionDate = ExtractedField<DateOnly>.Extracted(
                    new DateOnly(2026, 7, 25),
                    0.983m,
                    "2026-07-25"),
                TransactionTime = ExtractedField<TimeOnly>.Extracted(
                    new TimeOnly(11, 16),
                    0.912m,
                    "11:16"),
                TotalTax = ExtractedField<Money>.Extracted(Money.From(3.03m, "SEK"), 0.965m, "3,03"),
                Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK"), 0.979m, "53,41"),
                Items =
                [
                    new(ReceiptItemValues.From("BANAN", totalPrice: 14.90m, vatRate: 6.00m), 0.94m),
                    new(ReceiptItemValues.From("MJÖLK 1L", totalPrice: 38.51m, vatRate: 6.00m), 0.91m),
                ],
            },
            Uploaded.AddSeconds(12));

        api.Receipts.Add(receipt);

        return receipt;
    }

    [Fact]
    public async Task A_receipt_the_caller_cannot_have_is_not_found_whatever_the_reason()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var account = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        var stranger = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000ab02");

        Assert.NotEqual(account.Id, stranger);

        var theirs = Receipt.Upload(ReceiptId.New(), stranger, Uploaded);

        api.Receipts.Add(theirs);

        var answers = new List<string>();

        foreach (var id in new[] { ReceiptId.New().Value, theirs.Id.Value, Guid.Empty })
        {
            using var response = await api.GetAsync($"{List}/{id}");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

            answers.Add(await response.Content.ReadAsStringAsync());
        }

        Assert.Single(answers.Select(WithoutTraceId).Distinct(StringComparer.Ordinal));

        Assert.Equal(
            ReceiptErrors.NotFound.Code,
            JsonDocument.Parse(answers[0]).RootElement.GetProperty("errorCode").GetString());
    }

    private static ReceiptListItem Row(ReceiptId id, ReceiptStatus status, DateTimeOffset uploaded) =>
        new(id, status, WaitingReason: null, FailureReason: null, NextAutomaticRetryAtUtc: null, uploaded);

    private static async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }

    private static string WithoutTraceId(string body)
    {
        using var document = JsonDocument.Parse(body);

        return string.Join(
            ",",
            document.RootElement
                .EnumerateObject()
                .Where(member => !string.Equals(member.Name, "traceId", StringComparison.Ordinal))
                .Select(member => $"{member.Name}={member.Value}"));
    }
}
