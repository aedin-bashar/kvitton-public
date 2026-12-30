using System.Globalization;
using System.Net;
using System.Text.Json;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Application.Profile;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class InsightsEndpointTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly Guid Shop = Guid.Parse("8f6f6d3a-0000-4000-8000-0000000000d1");

    private static readonly DateTimeOffset Seen = new(2025, 3, 9, 12, 0, 0, TimeSpan.Zero);

    private static readonly Category Groceries = Category.CreateSystem(
        new CategoryId(Guid.Parse("c1000000-0000-4000-8000-000000000001")),
        "livsmedel",
        "Livsmedel",
        "Groceries",
        "shopping-cart",
        "#0d9488",
        1);

    private static readonly Category Restaurants = Category.CreateSystem(
        new CategoryId(Guid.Parse("c1000000-0000-4000-8000-000000000002")),
        "restaurang",
        "Restaurang & Café",
        "Restaurants & Cafés",
        "utensils",
        "#6366f1",
        2);

    private Guid _owner;

    [Theory]
    [InlineData("places")]
    [InlineData("trips")]
    [InlineData("merchants/8f6f6d3a-0000-4000-8000-0000000000d1")]
    [InlineData("items/price-history?normalisedName=milk")]
    public async Task Optional_history_period_rejects_partial_reversed_and_non_iso_bounds(string route)
    {
        await using var api = await SignedInAsync();
        var separator = route.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        foreach (var query in new[] { "from=2026-07-01", "from=2026-08-01&to=2026-07-31", "from=07/01/2026&to=2026-07-31" })
        {
            using var response = await api.GetAsync($"/api/insights/{route}{separator}{query}");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task Selected_month_reaches_each_history_read_model_with_the_authenticated_owner()
    {
        await using var api = await SignedInAsync();
        api.Profiles.Seed(new StoredUserProfile(
            _owner, string.Empty, "sv", "SEK", "Stockholm", "SE",
            59.3293m, 18.0686m, Seen));
        var start = new DateOnly(2026, 7, 1);
        var end = new DateOnly(2026, 7, 31);
        foreach (var route in new[] { "places", "trips" })
        {
            using var response = await api.GetAsync($"/api/insights/{route}?from=2026-07-01&to=2026-07-31");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal((start, end), api.PlacesInsights.LastBounds);
            Assert.Equal(_owner, api.PlacesInsights.LastRead);
        }

        using var merchant = await api.GetAsync($"/api/insights/merchants/{Shop}?from=2026-07-01&to=2026-07-31");
        Assert.Equal(HttpStatusCode.NotFound, merchant.StatusCode);
        Assert.Equal((start, end), api.MerchantInsights.LastBounds);
        Assert.Equal(_owner, api.MerchantInsights.LastRead!.Value.UserId);
        using var history = await api.GetAsync("/api/insights/items/price-history?normalisedName=milk&from=2026-07-01&to=2026-07-31");
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        Assert.Equal((start, end), api.ItemInsights.LastBounds);
        Assert.Equal(_owner, api.ItemInsights.LastHistoryRead!.Value.UserId);
    }

    [Fact]
    public async Task Trend_end_parameter_selects_the_last_calendar_bucket()
    {
        await using var api = await SignedInAsync();
        using var response = await api.GetAsync("/api/insights/spending-trend?granularity=month&end=2024-02-29");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("2024-02-29", json.RootElement.GetProperty("to").GetString());
        using var invalid = await api.GetAsync("/api/insights/spending-trend?end=not-a-date");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task A_merchant_the_caller_has_shopped_at_comes_back_as_the_page_the_mockup_draws()
    {
        await using var api = await SignedInAsync();

        api.MerchantInsights.Snapshots[Shop] = new MerchantSpendingSnapshot(
            "ICA Maxi Lindhagen",
            "Lindhagensgatan 76",
            "112 18",
            "Stockholm",
            "SE",
            "SEK",
            TotalSpent: 12480.00m,
            Visits: 47,
            FirstVisit: new DateOnly(2026, 1, 8),
            LastVisit: new DateOnly(2026, 7, 27),
            UsualItems:
            [
                new MerchantUsualItem("Arla Mellanmjölk 1,5 l", 19, 18.90m),
                new MerchantUsualItem("Kaffe Zoégas 450 g", 11, 79.00m),
            ]);

        using var response = await api.GetAsync($"/api/insights/merchants/{Shop}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(Shop, body.GetProperty("merchantId").GetGuid());
        Assert.Equal("ICA Maxi Lindhagen", body.GetProperty("name").GetString());
        Assert.Equal("Lindhagensgatan 76", body.GetProperty("address").GetString());
        Assert.Equal("Stockholm", body.GetProperty("city").GetString());
        Assert.Equal("SE", body.GetProperty("countryCode").GetString());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());
        Assert.Equal(12480.00m, body.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(47, body.GetProperty("visits").GetInt32());

        Assert.Equal(265.53m, body.GetProperty("averageBasket").GetDecimal());

        Assert.Equal("2026-01-08", body.GetProperty("firstVisit").GetString());
        Assert.Equal("2026-07-27", body.GetProperty("lastVisit").GetString());

        var items = body.GetProperty("usualItems").EnumerateArray().ToArray();
        Assert.Equal(2, items.Length);
        Assert.Equal("Arla Mellanmjölk 1,5 l", items[0].GetProperty("description").GetString());
        Assert.Equal(19, items[0].GetProperty("timesBought").GetInt32());
        Assert.Equal(18.90m, items[0].GetProperty("lastPrice").GetDecimal());

        Assert.Equal(_owner, api.MerchantInsights.LastRead!.Value.UserId);
        Assert.Equal(
            GetMerchantSpending.UsualItemCount,
            api.MerchantInsights.LastRead.Value.UsualItemLimit);
    }

    [Fact]
    public async Task A_merchant_the_caller_has_no_receipts_from_is_not_found()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/merchants/{Shop}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal(
            MerchantErrors.NotFound.Code,
            document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task The_empty_guid_is_answered_as_not_found_without_reaching_a_query()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/merchants/{Guid.Empty}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(api.MerchantInsights.LastRead);
    }

    [Fact]
    public async Task A_value_that_is_not_a_guid_matches_no_route()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/insights/merchants/not-a-guid");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync($"/api/insights/merchants/{Shop}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_unverified_caller_may_still_read_a_merchant_page()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var owner = api.Accounts.Add(Email, Password, emailVerified: false, KvittonRoles.User).Id;
        (await api.LoginAsync(Email, Password)).Dispose();

        api.MerchantInsights.Snapshots[Shop] = new MerchantSpendingSnapshot(
            "ICA Maxi Lindhagen",
            Address: null,
            PostalCode: null,
            City: null,
            CountryCode: null,
            CurrencyCode: "SEK",
            TotalSpent: 100m,
            Visits: 1,
            FirstVisit: null,
            LastVisit: null,
            UsualItems: []);

        using var response = await api.GetAsync($"/api/insights/merchants/{Shop}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(owner, api.MerchantInsights.LastRead!.Value.UserId);
    }

    [Fact]
    public async Task A_period_comes_back_as_the_overview_the_hub_card_draws()
    {
        await using var api = await SignedInAsync();

        var biggest = ReceiptId.New();

        api.SpendingInsights.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 100.00m),
            Row(new DateOnly(2026, 7, 9), 1299.00m, id: biggest),
            Row(new DateOnly(2026, 7, 20), 300.00m),
            Row(new DateOnly(2026, 6, 9), 800.00m),
        ];

        using var response = await api.GetAsync(
            "/api/insights/summary?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("2026-07-01", body.GetProperty("from").GetString());
        Assert.Equal("2026-07-31", body.GetProperty("to").GetString());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());
        Assert.Equal(1699.00m, body.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(3, body.GetProperty("receiptCount").GetInt32());
        Assert.Equal(0, body.GetProperty("receiptsWithoutTotal").GetInt32());

        Assert.Equal(566.33m, body.GetProperty("averageReceipt").GetDecimal());
        Assert.Equal(300.00m, body.GetProperty("medianReceipt").GetDecimal());
        Assert.Equal(1299.00m, body.GetProperty("largestReceipt").GetDecimal());
        Assert.Equal(biggest.Value, body.GetProperty("largestReceiptId").GetGuid());

        Assert.Equal("2026-06-01", body.GetProperty("previousFrom").GetString());
        Assert.Equal("2026-06-30", body.GetProperty("previousTo").GetString());
        Assert.Equal(800.00m, body.GetProperty("previousTotalSpent").GetDecimal());
        Assert.Equal(1, body.GetProperty("previousReceiptCount").GetInt32());

        Assert.Equal(112.4m, body.GetProperty("changePercentage").GetDecimal());

        Assert.Equal(_owner, api.SpendingInsights.LastRead!.Value.UserId);
        Assert.Equal(new DateOnly(2026, 6, 1), api.SpendingInsights.LastRead.Value.From);
        Assert.Equal(new DateOnly(2026, 7, 31), api.SpendingInsights.LastRead.Value.To);
    }

    [Fact]
    public async Task An_empty_period_answers_zero_spent_and_null_for_the_rest()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(
            "/api/insights/summary?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(0m, body.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(0, body.GetProperty("receiptCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("averageReceipt").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("medianReceipt").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("largestReceipt").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("largestReceiptId").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("changePercentage").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("currencyCode").ValueKind);
    }

    [Fact]
    public async Task A_request_with_no_period_gets_a_whole_calendar_month()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/insights/summary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        var from = Date(body, "from");
        var to = Date(body, "to");

        Assert.Equal(1, from.Day);
        Assert.Equal(from.Year, to.Year);
        Assert.Equal(from.Month, to.Month);
        Assert.Equal(DateTime.DaysInMonth(to.Year, to.Month), to.Day);

        Assert.Equal(from.AddDays(-1), Date(body, "previousTo"));
        Assert.Equal(from.AddMonths(-1), Date(body, "previousFrom"));
    }

    [Fact]
    public async Task Empty_date_parameters_are_read_as_no_period_rather_than_refused()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/insights/summary?from=&to=");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("?from=yesterday&to=2026-07-31")]
    [InlineData("?from=2026-07-01&to=31%2F07%2F2026")]
    [InlineData("?from=2026-13-01&to=2026-07-31")]
    public async Task A_date_that_is_not_yyyy_MM_dd_is_refused_without_reaching_a_query(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/summary{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());

        Assert.Null(api.SpendingInsights.LastRead);
    }

    [Theory]
    [InlineData("?from=2026-07-31&to=2026-07-01")]
    [InlineData("?from=2026-07-01")]
    [InlineData("?to=2026-07-31")]
    public async Task A_period_that_is_inverted_or_half_stated_is_refused(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/summary{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_summary()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/insights/summary");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_trend_comes_back_as_the_series_the_spending_view_draws()
    {
        await using var api = await SignedInAsync();

        var thisMonth = DateOnly.FromDateTime(DateTime.UtcNow);

        api.SpendingInsights.EarliestDate = thisMonth.AddYears(-4);
        api.SpendingInsights.Rows =
        [
            Row(thisMonth, 1200.00m),
            Row(thisMonth, 80.00m),
        ];

        using var response = await api.GetAsync("/api/insights/spending-trend");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("month", body.GetProperty("granularity").GetString());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());

        var points = body.GetProperty("points").EnumerateArray().ToArray();

        Assert.Equal(GetSpendingTrend.DefaultPeriods, points.Length);

        var newest = points[^1];

        Assert.Equal(1280.00m, newest.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(2, newest.GetProperty("receiptCount").GetInt32());
        Assert.Equal(0, newest.GetProperty("receiptsWithoutTotal").GetInt32());

        var from = Date(newest, "from");
        var to = Date(newest, "to");

        Assert.Equal(1, from.Day);
        Assert.Equal(thisMonth.Month, from.Month);
        Assert.Equal(DateTime.DaysInMonth(to.Year, to.Month), to.Day);
        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"{from.Year:D4}-{from.Month:D2}"),
            newest.GetProperty("key").GetString());

        Assert.Equal(426.67m, newest.GetProperty("rollingThreeMonthAverage").GetDecimal());
        Assert.Equal(106.67m, newest.GetProperty("rollingTwelveMonthAverage").GetDecimal());

        Assert.Equal(_owner, api.SpendingInsights.LastRead!.Value.UserId);
        Assert.Equal(Date(body, "from").AddMonths(-11), api.SpendingInsights.LastRead.Value.From);
    }

    [Fact]
    public async Task An_account_with_no_receipts_gets_a_full_chart_of_zeroes()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/insights/spending-trend?granularity=month&months=3");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var points = document.RootElement.GetProperty("points").EnumerateArray().ToArray();

        Assert.Equal(3, points.Length);
        Assert.All(points, point => Assert.Equal(0m, point.GetProperty("totalSpent").GetDecimal()));
        Assert.All(
            points,
            point => Assert.Equal(
                JsonValueKind.Null,
                point.GetProperty("rollingThreeMonthAverage").ValueKind));
    }

    [Theory]
    [InlineData("week", "week")]
    [InlineData("Month", "month")]
    [InlineData("YEAR", "year")]
    public async Task The_granularity_is_read_without_regard_to_case_and_answered_in_lower_case(
        string asked,
        string answered)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(
            $"/api/insights/spending-trend?granularity={asked}&months=2");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(answered, document.RootElement.GetProperty("granularity").GetString());
        Assert.Equal(2, document.RootElement.GetProperty("points").GetArrayLength());
    }

    [Fact]
    public async Task Empty_trend_parameters_are_read_as_the_defaults_rather_than_refused()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/insights/spending-trend?granularity=&months=");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal("month", document.RootElement.GetProperty("granularity").GetString());
        Assert.Equal(
            GetSpendingTrend.DefaultPeriods,
            document.RootElement.GetProperty("points").GetArrayLength());
    }

    [Theory]
    [InlineData("?granularity=quarter")]
    [InlineData("?granularity=2")]
    [InlineData("?months=twelve")]
    [InlineData("?months=1.5")]
    public async Task A_query_string_that_is_not_a_chart_is_refused_without_reaching_a_query(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/spending-trend{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());

        Assert.Null(api.SpendingInsights.LastRead);
    }

    [Theory]
    [InlineData("?months=0")]
    [InlineData("?months=-3")]
    [InlineData("?months=121")]
    public async Task A_count_of_bars_outside_the_bounds_is_refused(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/spending-trend{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_trend()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/insights/spending-trend");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_period_comes_back_as_the_breakdown_the_categories_view_draws()
    {
        await using var api = await SignedInAsync();

        api.Categories.Categories.AddRange([Groceries, Restaurants]);

        api.SpendingInsights.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 600.00m, category: Groceries.Id),
            Row(new DateOnly(2026, 7, 9), 200.00m, category: Groceries.Id),
            Row(new DateOnly(2026, 7, 20), 200.00m, category: Restaurants.Id),
            Row(new DateOnly(2026, 6, 9), 400.00m, category: Restaurants.Id),
        ];

        using var response = await api.GetAsync(
            "/api/insights/by-category?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("2026-07-01", body.GetProperty("from").GetString());
        Assert.Equal("2026-07-31", body.GetProperty("to").GetString());
        Assert.Equal("2026-06-01", body.GetProperty("previousFrom").GetString());
        Assert.Equal("2026-06-30", body.GetProperty("previousTo").GetString());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());
        Assert.Equal(1000.00m, body.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(3, body.GetProperty("receiptCount").GetInt32());
        Assert.Equal(0, body.GetProperty("receiptsWithoutTotal").GetInt32());

        var slices = body.GetProperty("categories").EnumerateArray().ToArray();

        Assert.Equal(2, slices.Length);

        Assert.Equal(Groceries.Id.Value, slices[0].GetProperty("categoryId").GetGuid());
        Assert.Equal("Livsmedel", slices[0].GetProperty("nameSv").GetString());
        Assert.Equal("Groceries", slices[0].GetProperty("nameEn").GetString());
        Assert.Equal("#0d9488", slices[0].GetProperty("colorHex").GetString());
        Assert.Equal(800.00m, slices[0].GetProperty("totalSpent").GetDecimal());
        Assert.Equal(2, slices[0].GetProperty("receiptCount").GetInt32());
        Assert.Equal(80.0m, slices[0].GetProperty("sharePercentage").GetDecimal());

        Assert.Equal(0m, slices[0].GetProperty("previousTotalSpent").GetDecimal());
        Assert.Equal(800.00m, slices[0].GetProperty("changeAmount").GetDecimal());
        Assert.Equal(
            JsonValueKind.Null,
            slices[0].GetProperty("changePercentage").ValueKind);

        Assert.Equal(Restaurants.Id.Value, slices[1].GetProperty("categoryId").GetGuid());
        Assert.Equal(200.00m, slices[1].GetProperty("totalSpent").GetDecimal());
        Assert.Equal(20.0m, slices[1].GetProperty("sharePercentage").GetDecimal());
        Assert.Equal(400.00m, slices[1].GetProperty("previousTotalSpent").GetDecimal());
        Assert.Equal(1, slices[1].GetProperty("previousReceiptCount").GetInt32());
        Assert.Equal(-200.00m, slices[1].GetProperty("changeAmount").GetDecimal());
        Assert.Equal(-50.0m, slices[1].GetProperty("changePercentage").GetDecimal());

        Assert.Equal(_owner, api.SpendingInsights.LastRead!.Value.UserId);
    }

    [Fact]
    public async Task A_receipt_that_was_never_filed_is_a_slice_that_names_no_category()
    {
        await using var api = await SignedInAsync();

        api.Categories.Categories.Add(Groceries);

        api.SpendingInsights.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 900.00m, category: Groceries.Id),
            Row(new DateOnly(2026, 7, 9), 100.00m),
        ];

        using var response = await api.GetAsync(
            "/api/insights/by-category?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var slices = document.RootElement.GetProperty("categories").EnumerateArray().ToArray();
        var unfiled = slices[1];

        Assert.Equal(JsonValueKind.Null, unfiled.GetProperty("categoryId").ValueKind);
        Assert.Equal(JsonValueKind.Null, unfiled.GetProperty("nameSv").ValueKind);
        Assert.Equal(JsonValueKind.Null, unfiled.GetProperty("colorHex").ValueKind);
        Assert.Equal(100.00m, unfiled.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(1, unfiled.GetProperty("receiptCount").GetInt32());

        Assert.Equal(10.0m, unfiled.GetProperty("sharePercentage").GetDecimal());
        Assert.Equal(
            100m,
            slices.Sum(slice => slice.GetProperty("sharePercentage").GetDecimal()));
    }

    [Fact]
    public async Task A_period_with_nothing_in_it_comes_back_with_no_slices()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(
            "/api/insights/by-category?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(0m, document.RootElement.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(0, document.RootElement.GetProperty("categories").GetArrayLength());
    }

    [Theory]
    [InlineData("?from=2026-07-01")]
    [InlineData("?to=2026-07-31")]
    [InlineData("?from=07%2F01%2F2026&to=2026-07-31")]
    [InlineData("?from=2026-07-31&to=2026-07-01")]
    public async Task A_query_string_that_is_not_a_period_gets_no_breakdown(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/by-category{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_breakdown()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/insights/by-category");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_shops_of_a_period_come_back_as_the_two_lists_the_mockup_draws()
    {
        await using var api = await SignedInAsync();

        var ica = api.Merchants.Existing("ICA Maxi Lindhagen", Seen).Id;
        var gateau = api.Merchants.Existing("Gateau Kungsholmen", Seen).Id;

        api.SpendingInsights.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 1000.00m, merchant: ica),
            Row(new DateOnly(2026, 7, 9), 284.00m, merchant: ica),
            Row(new DateOnly(2026, 7, 14), 468.00m, merchant: gateau),
        ];

        api.SpendingInsights.MerchantFirstVisits =
        [
            new MerchantFirstVisit(ica, new DateOnly(2025, 3, 9)),
            new MerchantFirstVisit(gateau, new DateOnly(2026, 7, 14)),
        ];

        using var response = await api.GetAsync(
            "/api/insights/by-merchant?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("2026-07-01", body.GetProperty("from").GetString());
        Assert.Equal("2026-07-31", body.GetProperty("to").GetString());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());
        Assert.Equal(1752.00m, body.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(3, body.GetProperty("receiptCount").GetInt32());
        Assert.Equal(0, body.GetProperty("receiptsWithoutTotal").GetInt32());
        Assert.Equal(0, body.GetProperty("receiptsWithoutMerchant").GetInt32());
        Assert.Equal(2, body.GetProperty("merchantCount").GetInt32());

        var shops = body.GetProperty("merchants").EnumerateArray().ToArray();

        Assert.Equal(2, shops.Length);
        Assert.Equal(ica.Value, shops[0].GetProperty("merchantId").GetGuid());
        Assert.Equal("ICA Maxi Lindhagen", shops[0].GetProperty("name").GetString());
        Assert.Equal(1284.00m, shops[0].GetProperty("totalSpent").GetDecimal());
        Assert.Equal(2, shops[0].GetProperty("visits").GetInt32());
        Assert.Equal(642.00m, shops[0].GetProperty("averageBasket").GetDecimal());
        Assert.Equal(gateau.Value, shops[1].GetProperty("merchantId").GetGuid());

        var arrivals = body.GetProperty("newMerchants").EnumerateArray().ToArray();

        Assert.Single(arrivals);
        Assert.Equal("Gateau Kungsholmen", arrivals[0].GetProperty("name").GetString());
        Assert.Equal("2026-07-14", arrivals[0].GetProperty("firstVisit").GetString());
        Assert.Equal(1, body.GetProperty("newMerchantCount").GetInt32());

        Assert.Equal(_owner, api.SpendingInsights.LastRead!.Value.UserId);
        Assert.Equal(_owner, api.SpendingInsights.LastFirstVisitsRead);
    }

    [Fact]
    public async Task The_top_parameter_is_read_off_the_query_string()
    {
        await using var api = await SignedInAsync();

        var expensive = api.Merchants.Existing("Elgiganten Kungens kurva", Seen).Id;
        var café = api.Merchants.Existing("Espresso House", Seen).Id;

        api.SpendingInsights.Rows =
        [
            Row(new DateOnly(2026, 7, 2), 5000.00m, merchant: expensive),
            Row(new DateOnly(2026, 7, 3), 78.00m, merchant: café),
            Row(new DateOnly(2026, 7, 4), 78.00m, merchant: café),
        ];

        using var response = await api.GetAsync(
            "/api/insights/by-merchant?from=2026-07-01&to=2026-07-31&top=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var shops = document.RootElement.GetProperty("merchants").EnumerateArray().ToArray();

        Assert.Equal(2, shops.Length);
        Assert.Equal(expensive.Value, shops[0].GetProperty("merchantId").GetGuid());
        Assert.Equal(café.Value, shops[1].GetProperty("merchantId").GetGuid());
    }

    [Fact]
    public async Task A_period_with_nothing_in_it_comes_back_with_no_shops()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(
            "/api/insights/by-merchant?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(0, document.RootElement.GetProperty("merchants").GetArrayLength());
        Assert.Equal(0, document.RootElement.GetProperty("newMerchants").GetArrayLength());
        Assert.Equal(0, document.RootElement.GetProperty("merchantCount").GetInt32());
    }

    [Theory]
    [InlineData("?from=2026-07-01")]
    [InlineData("?to=2026-07-31")]
    [InlineData("?from=07%2F01%2F2026&to=2026-07-31")]
    [InlineData("?from=2026-07-31&to=2026-07-01")]
    [InlineData("?top=many")]
    [InlineData("?top=0")]
    [InlineData("?top=101")]
    public async Task A_query_string_that_is_not_a_list_of_shops_gets_none(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/by-merchant{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_shops()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/insights/by-merchant");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_items_of_a_period_come_back_as_the_list_the_mockup_draws()
    {
        await using var api = await SignedInAsync();

        var basket = ReceiptId.New();

        api.ItemInsights.Lines =
        [
            Line("ARLA MELLANMJÖLK 1,5L", new DateOnly(2026, 7, 2), 16.60m, basket),
            Line("KAFFE ZOÉGAS 450G", new DateOnly(2026, 7, 2), 79.00m, basket),
            Line("Arla Mellanmjölk 1,5 l", new DateOnly(2026, 7, 20), 18.90m),
        ];

        using var response = await api.GetAsync(
            "/api/insights/items/top?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("2026-07-01", body.GetProperty("from").GetString());
        Assert.Equal("2026-07-31", body.GetProperty("to").GetString());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());
        Assert.Equal(2, body.GetProperty("itemCount").GetInt32());
        Assert.Equal(3, body.GetProperty("linesCounted").GetInt32());
        Assert.Equal(0, body.GetProperty("linesWithoutTotal").GetInt32());
        Assert.Equal(0, body.GetProperty("linesWithoutKey").GetInt32());
        Assert.Equal(2, body.GetProperty("receiptsWithItems").GetInt32());
        Assert.Equal(1.50m, body.GetProperty("averageItemsPerReceipt").GetDecimal());
        Assert.Equal(38.17m, body.GetProperty("averageItemPrice").GetDecimal());

        var items = body.GetProperty("items").EnumerateArray().ToArray();

        Assert.Equal(2, items.Length);
        Assert.Equal("arla mellanmjölk", items[0].GetProperty("normalisedName").GetString());
        Assert.Equal("Arla Mellanmjölk 1,5 l", items[0].GetProperty("label").GetString());
        Assert.Equal(2, items[0].GetProperty("timesBought").GetInt32());
        Assert.Equal(35.50m, items[0].GetProperty("totalSpent").GetDecimal());
        Assert.Equal(16.60m, items[0].GetProperty("firstUnitPrice").GetDecimal());
        Assert.Equal(18.90m, items[0].GetProperty("latestUnitPrice").GetDecimal());
        Assert.Equal(13.9m, items[0].GetProperty("priceChangePercent").GetDecimal());
        Assert.Equal("kaffe zoégas", items[1].GetProperty("normalisedName").GetString());

        Assert.Equal(_owner, api.ItemInsights.LastRead!.Value.UserId);
    }

    [Fact]
    public async Task The_top_parameter_of_the_item_list_is_read_off_the_query_string()
    {
        await using var api = await SignedInAsync();

        api.ItemInsights.Lines =
        [
            Line("MJÖLK", new DateOnly(2026, 7, 2), 18.00m),
            Line("MJÖLK", new DateOnly(2026, 7, 3), 18.00m),
            Line("DISKMASKIN", new DateOnly(2026, 7, 4), 6990.00m),
        ];

        using var response = await api.GetAsync(
            "/api/insights/items/top?from=2026-07-01&to=2026-07-31&top=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        var items = document.RootElement.GetProperty("items").EnumerateArray().ToArray();

        Assert.Equal(2, items.Length);
        Assert.Equal("mjölk", items[0].GetProperty("normalisedName").GetString());
        Assert.Equal("diskmaskin", items[1].GetProperty("normalisedName").GetString());
    }

    [Fact]
    public async Task A_period_with_nothing_in_it_comes_back_with_no_items()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(
            "/api/insights/items/top?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(0, document.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(0, document.RootElement.GetProperty("itemCount").GetInt32());
        Assert.Equal(
            JsonValueKind.Null,
            document.RootElement.GetProperty("averageItemsPerReceipt").ValueKind);
    }

    [Theory]
    [InlineData("?from=2026-07-01")]
    [InlineData("?to=2026-07-31")]
    [InlineData("?from=07%2F01%2F2026&to=2026-07-31")]
    [InlineData("?from=2026-07-31&to=2026-07-01")]
    [InlineData("?top=many")]
    [InlineData("?top=0")]
    [InlineData("?top=101")]
    public async Task A_query_string_that_is_not_a_list_of_items_gets_none(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/items/top{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_items()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/insights/items/top");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_price_history_comes_back_as_the_series_the_items_view_draws()
    {
        await using var api = await SignedInAsync();

        var ica = api.Merchants.Existing("ICA Maxi Lindhagen", Seen).Id;
        var willys = api.Merchants.Existing("Willys Hornsberg", Seen).Id;

        api.ItemInsights.Purchases =
        [
            Purchase("ARLA MELLANMJÖLK 1,5L", new DateOnly(2026, 1, 12), 16.60m, ica),
            Purchase("Arla Mellanmjölk 1,5 l", new DateOnly(2026, 7, 20), 18.90m, ica),
            Purchase("ARLA MELLANMJÖLK 1,5L", new DateOnly(2026, 7, 21), 16.50m, willys),
        ];

        using var response = await api.GetAsync(
            "/api/insights/items/price-history?normalisedName=arla%20mellanmj%C3%B6lk");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("arla mellanmjölk", body.GetProperty("normalisedName").GetString());
        Assert.Equal("ARLA MELLANMJÖLK 1,5L", body.GetProperty("label").GetString());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());
        Assert.Equal(3, body.GetProperty("timesBought").GetInt32());
        Assert.Equal("2026-01-12", body.GetProperty("firstPurchase").GetString());
        Assert.Equal("2026-07-21", body.GetProperty("latestPurchase").GetString());
        Assert.Equal(16.60m, body.GetProperty("firstUnitPrice").GetDecimal());
        Assert.Equal(16.50m, body.GetProperty("latestUnitPrice").GetDecimal());
        Assert.Equal(16.50m, body.GetProperty("lowestUnitPrice").GetDecimal());
        Assert.Equal(18.90m, body.GetProperty("highestUnitPrice").GetDecimal());
        Assert.Equal(0, body.GetProperty("purchasesWithoutUnitPrice").GetInt32());
        Assert.Equal(0, body.GetProperty("purchasesWithoutMerchant").GetInt32());

        var shops = body.GetProperty("merchants").EnumerateArray().ToArray();

        Assert.Equal(2, shops.Length);
        Assert.Equal(willys.Value, shops[0].GetProperty("merchantId").GetGuid());
        Assert.Equal("Willys Hornsberg", shops[0].GetProperty("name").GetString());
        Assert.Equal(16.50m, shops[0].GetProperty("latestUnitPrice").GetDecimal());
        Assert.Equal(ica.Value, shops[1].GetProperty("merchantId").GetGuid());

        Assert.Equal(13.9m, shops[1].GetProperty("priceChangePercent").GetDecimal());
        Assert.Equal(-0.6m, body.GetProperty("priceChangePercent").GetDecimal());

        var points = shops[1].GetProperty("points").EnumerateArray().ToArray();

        Assert.Equal(2, points.Length);
        Assert.Equal("2026-01-12", points[0].GetProperty("date").GetString());
        Assert.Equal(16.60m, points[0].GetProperty("unitPrice").GetDecimal());
        Assert.Equal("2026-07-20", points[1].GetProperty("date").GetString());

        Assert.Equal(
            (_owner, "arla mellanmjölk", (MerchantId?)null),
            api.ItemInsights.LastHistoryRead);
    }

    [Fact]
    public async Task The_shop_on_a_price_history_is_read_off_the_query_string()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(
            $"/api/insights/items/price-history?normalisedName=mj%C3%B6lk&merchantId={Shop}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(
            (_owner, "mjölk", (MerchantId?)new MerchantId(Shop)),
            api.ItemInsights.LastHistoryRead);
    }

    [Fact]
    public async Task An_item_never_bought_comes_back_as_an_empty_history()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(
            "/api/insights/items/price-history?normalisedName=kaviar");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("kaviar", body.GetProperty("normalisedName").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("label").ValueKind);
        Assert.Equal(0, body.GetProperty("timesBought").GetInt32());
        Assert.Equal(0, body.GetProperty("merchants").GetArrayLength());
    }

    [Theory]
    [InlineData("")]
    [InlineData("?normalisedName=")]
    [InlineData("?normalisedName=mj%C3%B6lk&merchantId=butiken")]
    [InlineData("?normalisedName=mj%C3%B6lk&merchantId=00000000-0000-0000-0000-000000000000")]
    public async Task A_query_string_that_is_not_an_item_gets_no_history(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/items/price-history{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_price_history()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync(
            "/api/insights/items/price-history?normalisedName=mj%C3%B6lk");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_period_comes_back_as_the_vat_report_the_mockup_draws()
    {
        await using var api = await SignedInAsync();

        var ica = ReceiptId.New();
        var espresso = ReceiptId.New();
        var noBreakdown = ReceiptId.New();

        api.VatInsights.Receipts =
        [
            new VatReceiptRow(ica, new DateOnly(2026, 7, 2), 32.38m, null, "SEK", false),
            new VatReceiptRow(espresso, new DateOnly(2026, 7, 9), 8.68m, 4.00m, "SEK", false),
            new VatReceiptRow(noBreakdown, new DateOnly(2026, 7, 20), 40.00m, null, "SEK", false),
        ];
        api.VatInsights.Lines =
        [
            new VatRateLineRow(ica, 25.00m, 18.56m),
            new VatRateLineRow(ica, 12.00m, 13.82m),
            new VatRateLineRow(espresso, 12.00m, 8.68m),
        ];

        using var response = await api.GetAsync("/api/insights/vat?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("2026-07-01", body.GetProperty("from").GetString());
        Assert.Equal("2026-07-31", body.GetProperty("to").GetString());
        Assert.False(body.GetProperty("businessOnly").GetBoolean());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());
        Assert.Equal(41.06m, body.GetProperty("totalVat").GetDecimal());
        Assert.Equal(4.00m, body.GetProperty("tipTotal").GetDecimal());
        Assert.Equal(3, body.GetProperty("receiptCount").GetInt32());
        Assert.Equal(3, body.GetProperty("receiptsWithVat").GetInt32());
        Assert.Equal(2, body.GetProperty("receiptsWithBreakdown").GetInt32());
        Assert.Equal(1, body.GetProperty("receiptsWithVatButNoBreakdown").GetInt32());
        Assert.Equal(40.00m, body.GetProperty("unbrokenTaxTotal").GetDecimal());

        var rates = body.GetProperty("rates").EnumerateArray().ToArray();
        Assert.Equal(2, rates.Length);
        Assert.Equal(25.00m, rates[0].GetProperty("rate").GetDecimal());
        Assert.Equal(18.56m, rates[0].GetProperty("amount").GetDecimal());
        Assert.Equal(12.00m, rates[1].GetProperty("rate").GetDecimal());
        Assert.Equal(22.50m, rates[1].GetProperty("amount").GetDecimal());
        Assert.Equal(2, rates[1].GetProperty("receiptCount").GetInt32());

        Assert.Equal(_owner, api.VatInsights.LastReceiptsRead!.Value.UserId);
        Assert.False(api.VatInsights.LastReceiptsRead.Value.BusinessOnly);
    }

    [Fact]
    public async Task The_business_only_flag_is_read_off_the_query_string()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(
            "/api/insights/vat?from=2026-07-01&to=2026-07-31&businessOnly=true");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.True(document.RootElement.GetProperty("businessOnly").GetBoolean());

        Assert.True(api.VatInsights.LastReceiptsRead!.Value.BusinessOnly);
        Assert.True(api.VatInsights.LastRateLinesRead!.Value.BusinessOnly);
    }

    [Fact]
    public async Task A_period_with_no_vat_comes_back_with_no_rates()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/insights/vat?from=2026-07-01&to=2026-07-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal(0m, document.RootElement.GetProperty("totalVat").GetDecimal());
        Assert.Equal(0, document.RootElement.GetProperty("rates").GetArrayLength());
    }

    [Theory]
    [InlineData("?from=2026-07-01")]
    [InlineData("?from=07%2F01%2F2026&to=2026-07-31")]
    [InlineData("?from=2026-07-31&to=2026-07-01")]
    [InlineData("?from=2026-07-01&to=2026-07-31&businessOnly=maybe")]
    public async Task A_query_string_that_is_not_a_vat_report_gets_no_report(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/vat{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_vat_report()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/insights/vat");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_places_view_comes_back_as_pins_and_a_city_list()
    {
        await using var api = await SignedInAsync();
        api.Profiles.SeedFor(_owner);

        var ica = LocatedShop(api, "ICA Maxi Lindhagen", "Stockholm", 59.3326m, 18.0075m);
        var gbg = LocatedShop(api, "ICA Focus", "Göteborg", 57.7000m, 11.9700m);

        api.PlacesInsights.Rows =
        [
            Place(ica, 1000.00m, new DateOnly(2026, 3, 4)),
            Place(ica, 284.00m, new DateOnly(2026, 7, 9)),
            Place(gbg, 468.00m, new DateOnly(2026, 5, 14)),
        ];

        using var response = await api.GetAsync("/api/insights/places");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());
        Assert.Equal(1752.00m, body.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(3, body.GetProperty("receiptCount").GetInt32());
        Assert.Equal(0, body.GetProperty("receiptsWithoutMerchant").GetInt32());
        Assert.Equal(0, body.GetProperty("receiptsWithoutCoordinates").GetInt32());
        Assert.Equal(2, body.GetProperty("merchantCount").GetInt32());
        Assert.Equal(2, body.GetProperty("mappedMerchantCount").GetInt32());

        var pins = body.GetProperty("pins").EnumerateArray().ToArray();
        Assert.Equal(2, pins.Length);
        Assert.Equal(ica.Value, pins[0].GetProperty("merchantId").GetGuid());
        Assert.Equal("ICA Maxi Lindhagen", pins[0].GetProperty("name").GetString());
        Assert.Equal("Stockholm", pins[0].GetProperty("city").GetString());
        Assert.Equal(59.3326m, pins[0].GetProperty("latitude").GetDecimal());
        Assert.Equal(1284.00m, pins[0].GetProperty("totalSpent").GetDecimal());
        Assert.Equal(2, pins[0].GetProperty("visits").GetInt32());
        Assert.Equal("2026-03-04", pins[0].GetProperty("firstVisit").GetString());
        Assert.Equal("2026-07-09", pins[0].GetProperty("lastVisit").GetString());

        var cities = body.GetProperty("cities").EnumerateArray().ToArray();
        Assert.Equal(["Stockholm", "Göteborg"], cities.Select(city => city.GetProperty("city").GetString()));
        Assert.Equal(2, cities[0].GetProperty("receiptCount").GetInt32());
        Assert.Equal(1284.00m, cities[0].GetProperty("totalSpent").GetDecimal());

        Assert.Equal(_owner, api.PlacesInsights.LastRead);
    }

    [Fact]
    public async Task A_shop_with_no_coordinates_is_a_city_and_off_the_map()
    {
        await using var api = await SignedInAsync();
        api.Profiles.SeedFor(_owner);

        var visby = UnlocatedShop(api, "Coop Visby", "Visby");
        api.PlacesInsights.Rows = [Place(visby, 250.00m, new DateOnly(2026, 6, 12))];

        using var response = await api.GetAsync("/api/insights/places");

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Empty(body.GetProperty("pins").EnumerateArray());
        Assert.Equal("Visby", Assert.Single(body.GetProperty("cities").EnumerateArray()).GetProperty("city").GetString());
        Assert.Equal(1, body.GetProperty("receiptsWithoutCoordinates").GetInt32());
        Assert.Equal(0, body.GetProperty("mappedMerchantCount").GetInt32());
    }

    [Fact]
    public async Task A_home_city_gives_every_pin_a_distance_and_the_distribution_four_bands()
    {
        await using var api = await SignedInAsync();
        api.Profiles.Seed(new StoredUserProfile(
            _owner,
            DisplayName: string.Empty,
            LanguageCode: "sv",
            CurrencyCode: "SEK",
            HomeCity: "Stockholm",
            HomeCountryCode: "SE",
            HomeLatitude: 59.3293m,
            HomeLongitude: 18.0686m,
            HomeGeocodedAtUtc: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        var far = LocatedShop(api, "ICA Focus", "Göteborg", 57.7089m, 11.9746m);
        api.PlacesInsights.Rows = [Place(far, 900.00m, new DateOnly(2026, 7, 9))];

        using var response = await api.GetAsync("/api/insights/places");

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("available", body.GetProperty("homeAvailability").GetString());

        var pin = Assert.Single(body.GetProperty("pins").EnumerateArray());
        Assert.InRange(pin.GetProperty("distanceFromHomeKm").GetDouble(), 390.0, 410.0);

        var bands = body.GetProperty("distanceFromHome").EnumerateArray().ToArray();
        Assert.Equal(["homeArea", "nearby", "regional", "farAfield"],
            bands.Select(band => band.GetProperty("band").GetString()));
        Assert.Equal(900.00m, bands[3].GetProperty("totalSpent").GetDecimal());
        Assert.Equal(JsonValueKind.Null, bands[3].GetProperty("maxKm").ValueKind);
    }

    [Fact]
    public async Task With_no_home_city_the_distribution_is_empty_and_says_why()
    {
        await using var api = await SignedInAsync();
        api.Profiles.SeedFor(_owner);

        var ica = LocatedShop(api, "ICA", "Stockholm", 59.33m, 18.06m);
        api.PlacesInsights.Rows = [Place(ica, 100.00m, new DateOnly(2026, 7, 1))];

        using var response = await api.GetAsync("/api/insights/places");

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("notSet", body.GetProperty("homeAvailability").GetString());
        Assert.Empty(body.GetProperty("distanceFromHome").EnumerateArray());

        var pin = Assert.Single(body.GetProperty("pins").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, pin.GetProperty("distanceFromHomeKm").ValueKind);
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_places_view()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/insights/places");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Consecutive_receipts_away_from_home_come_back_as_one_trip()
    {
        await using var api = await SignedInAsync();
        api.Profiles.Seed(new StoredUserProfile(
            _owner,
            DisplayName: string.Empty,
            LanguageCode: "sv",
            CurrencyCode: "SEK",
            HomeCity: "Stockholm",
            HomeCountryCode: "SE",
            HomeLatitude: 59.3293m,
            HomeLongitude: 18.0686m,
            HomeGeocodedAtUtc: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        var gbg = LocatedShop(api, "ICA Focus", "Göteborg", 57.7089m, 11.9746m);

        api.PlacesInsights.Rows =
        [
            Place(gbg, 500.00m, new DateOnly(2026, 5, 12)),
            Place(gbg, 340.00m, new DateOnly(2026, 5, 13)),
            Place(gbg, 2400.00m, new DateOnly(2026, 5, 14)),
        ];

        using var response = await api.GetAsync("/api/insights/trips");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("available", body.GetProperty("homeAvailability").GetString());

        var trip = Assert.Single(body.GetProperty("trips").EnumerateArray());
        Assert.Equal("Göteborg", trip.GetProperty("city").GetString());
        Assert.Equal("SE", trip.GetProperty("countryCode").GetString());
        Assert.Equal("2026-05-12", trip.GetProperty("startDate").GetString());
        Assert.Equal("2026-05-14", trip.GetProperty("endDate").GetString());
        Assert.Equal(3, trip.GetProperty("receiptCount").GetInt32());
        Assert.Equal(3240.00m, trip.GetProperty("totalSpent").GetDecimal());
        Assert.Equal("SEK", trip.GetProperty("currencyCode").GetString());
        Assert.InRange(trip.GetProperty("distanceFromHomeKm").GetDouble(), 390.0, 410.0);

        Assert.Equal(_owner, api.PlacesInsights.LastRead);
    }

    [Fact]
    public async Task A_shop_near_home_produces_no_trip()
    {
        await using var api = await SignedInAsync();
        api.Profiles.Seed(new StoredUserProfile(
            _owner,
            DisplayName: string.Empty,
            LanguageCode: "sv",
            CurrencyCode: "SEK",
            HomeCity: "Stockholm",
            HomeCountryCode: "SE",
            HomeLatitude: 59.3293m,
            HomeLongitude: 18.0686m,
            HomeGeocodedAtUtc: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        var local = LocatedShop(api, "ICA Maxi Lindhagen", "Stockholm", 59.3326m, 18.0075m);
        api.PlacesInsights.Rows = [Place(local, 200.00m, new DateOnly(2026, 5, 12))];

        using var response = await api.GetAsync("/api/insights/trips");

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Empty(document.RootElement.GetProperty("trips").EnumerateArray());
    }

    [Fact]
    public async Task With_no_home_city_the_response_says_why_instead_of_an_empty_list()
    {
        await using var api = await SignedInAsync();
        api.Profiles.SeedFor(_owner);

        var gbg = LocatedShop(api, "ICA Focus", "Göteborg", 57.7089m, 11.9746m);
        api.PlacesInsights.Rows = [Place(gbg, 500.00m, new DateOnly(2026, 5, 12))];

        using var response = await api.GetAsync("/api/insights/trips");

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("notSet", body.GetProperty("homeAvailability").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("unlocatedHomeCity").ValueKind);
        Assert.Empty(body.GetProperty("trips").EnumerateArray());
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_trips_view()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/insights/trips");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_named_month_comes_back_as_a_square_per_day_with_the_heatmap_figures()
    {
        await using var api = await SignedInAsync();

        api.SpendingInsights.Rows =
        [
            Row(new DateOnly(2026, 7, 9), 250.50m, time: new TimeOnly(17, 30)),
            Row(new DateOnly(2026, 7, 9), 49.50m, time: new TimeOnly(17, 45)),
            Row(new DateOnly(2026, 7, 6), 100.00m, time: null),
        ];

        using var response = await api.GetAsync("/api/insights/calendar?year=2026&month=7");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(2026, body.GetProperty("year").GetInt32());
        Assert.Equal(7, body.GetProperty("month").GetInt32());
        Assert.Equal("2026-07-01", body.GetProperty("from").GetString());
        Assert.Equal("2026-07-31", body.GetProperty("to").GetString());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());

        var days = body.GetProperty("days").EnumerateArray().ToArray();
        Assert.Equal(31, days.Length);

        var ninth = days.Single(day => day.GetProperty("date").GetString() == "2026-07-09");
        Assert.Equal(300.00m, ninth.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(2, ninth.GetProperty("receiptCount").GetInt32());

        var tenth = days.Single(day => day.GetProperty("date").GetString() == "2026-07-10");
        Assert.Equal(0m, tenth.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(0, tenth.GetProperty("receiptCount").GetInt32());

        Assert.Equal("thursday", body.GetProperty("mostCommonWeekday").GetString());
        Assert.Equal(17, body.GetProperty("mostCommonHour").GetInt32());
        Assert.Equal(1, body.GetProperty("receiptsWithoutTime").GetInt32());
        Assert.Equal(29, body.GetProperty("daysWithoutPurchase").GetInt32());

        Assert.Equal(_owner, api.SpendingInsights.LastRead!.Value.UserId);
        Assert.Equal(new DateOnly(2026, 7, 1), api.SpendingInsights.LastRead.Value.From);
        Assert.Equal(new DateOnly(2026, 7, 31), api.SpendingInsights.LastRead.Value.To);
    }

    [Fact]
    public async Task A_request_with_no_month_gets_the_month_the_clock_is_in()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/insights/calendar");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        var from = Date(body, "from");
        var to = Date(body, "to");

        Assert.Equal(1, from.Day);
        Assert.Equal(body.GetProperty("year").GetInt32(), from.Year);
        Assert.Equal(body.GetProperty("month").GetInt32(), from.Month);
        Assert.Equal(DateTime.DaysInMonth(to.Year, to.Month), to.Day);
        Assert.Equal(DateTime.DaysInMonth(to.Year, to.Month), body.GetProperty("days").GetArrayLength());
    }

    [Fact]
    public async Task An_empty_month_answers_zero_squares_and_no_heatmap_figures()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/insights/calendar?year=2026&month=7");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(31, body.GetProperty("days").GetArrayLength());
        Assert.Equal(31, body.GetProperty("daysWithoutPurchase").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("mostCommonWeekday").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("mostCommonHour").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("currencyCode").ValueKind);
    }

    [Fact]
    public async Task Empty_calendar_parameters_are_read_as_no_month_rather_than_refused()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/insights/calendar?year=&month=");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("?year=twothousand&month=7")]
    [InlineData("?year=2026&month=july")]
    [InlineData("?year=2026.5&month=7")]
    public async Task A_query_string_that_is_not_a_month_is_refused_without_reaching_a_query(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/calendar{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());

        Assert.Null(api.SpendingInsights.LastRead);
    }

    [Theory]
    [InlineData("?year=2026")]
    [InlineData("?month=7")]
    [InlineData("?year=2026&month=13")]
    [InlineData("?year=2026&month=0")]
    public async Task A_month_that_is_half_stated_or_out_of_range_is_refused(string query)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync($"/api/insights/calendar{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_calendar_view()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/insights/calendar");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_forecast_projects_the_pace_so_far_across_the_whole_month()
    {
        await using var api = await SignedInAsync();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);

        api.SpendingInsights.Rows = [Row(monthStart, 100.00m)];

        using var response = await api.GetAsync("/api/insights/forecast");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        var daysElapsed = body.GetProperty("daysElapsed").GetInt32();
        var daysInMonth = body.GetProperty("daysInMonth").GetInt32();

        Assert.Equal(today.Day, daysElapsed);
        Assert.Equal(DateTime.DaysInMonth(today.Year, today.Month), daysInMonth);
        Assert.Equal(100.00m, body.GetProperty("spentSoFar").GetDecimal());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());

        var expectedProjection = Math.Round(100.00m / daysElapsed * daysInMonth, 2, MidpointRounding.ToEven);
        Assert.Equal(expectedProjection, body.GetProperty("projectedTotal").GetDecimal());

        var monthEnd = new DateOnly(today.Year, today.Month, daysInMonth);
        var previousMonthStart = monthStart.AddMonths(-1);

        Assert.Equal(_owner, api.SpendingInsights.LastRead!.Value.UserId);
        Assert.Equal(previousMonthStart, api.SpendingInsights.LastRead.Value.From);
        Assert.Equal(monthEnd, api.SpendingInsights.LastRead.Value.To);
    }

    [Fact]
    public async Task A_month_with_nothing_spent_yet_projects_to_zero()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/insights/forecast");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(0m, body.GetProperty("spentSoFar").GetDecimal());
        Assert.Equal(0m, body.GetProperty("projectedTotal").GetDecimal());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("currencyCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("changePercentage").ValueKind);
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_forecast()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/insights/forecast");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static PlaceReceiptRow Place(MerchantId? merchant, decimal? total, DateOnly? date) =>
        new(ReceiptId.New(), merchant, date, total, total is null ? null : "SEK");

    private static MerchantId LocatedShop(
        AuthApiHarness api,
        string name,
        string city,
        decimal latitude,
        decimal longitude)
    {
        var merchant = api.Merchants.Existing(name, Seen);

        merchant.DescribeAddress(address: null, postalCode: null, city, CountryCode.From("SE"));
        merchant.RecordGeocodeSuccess(latitude, longitude, Seen);

        return merchant.Id;
    }

    private static MerchantId UnlocatedShop(AuthApiHarness api, string name, string city)
    {
        var merchant = api.Merchants.Existing(name, Seen);

        merchant.DescribeAddress(address: null, postalCode: null, city, CountryCode.From("SE"));

        return merchant.Id;
    }

    private static ItemLineRow Line(
        string description,
        DateOnly date,
        decimal totalPrice,
        ReceiptId? receipt = null) =>
        new(
            receipt ?? ReceiptId.New(),
            NormalisedItemName.TryFrom(description, out var key) ? key.Value : null,
            description,
            date,
            1m,
            totalPrice,
            totalPrice,
            "SEK");

    private static ItemPriceRow Purchase(
        string description,
        DateOnly date,
        decimal unitPrice,
        MerchantId merchant) =>
        new(description, merchant, date, 1m, unitPrice, unitPrice, "SEK");

    private static SpendingReceiptRow Row(
        DateOnly date,
        decimal? total,
        ReceiptId? id = null,
        CategoryId? category = null,
        MerchantId? merchant = null,
        TimeOnly? time = null) =>
        new(id ?? ReceiptId.New(), date, total, total is null ? null : "SEK", category, merchant, time);

    private static DateOnly Date(JsonElement body, string property) =>
        DateOnly.ParseExact(
            body.GetProperty(property).GetString()!,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture);

    private async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        _owner = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User).Id;

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
