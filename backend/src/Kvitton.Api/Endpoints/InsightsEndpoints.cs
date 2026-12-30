using System.Globalization;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;

namespace Kvitton.Api.Endpoints;

public sealed record MerchantUsualItemResponse(
    string Description,
    int TimesBought,
    decimal? LastPrice);

public sealed record MerchantInsightsResponse(
    Guid MerchantId,
    string Name,
    string? Address,
    string? PostalCode,
    string? City,
    string? CountryCode,
    string? CurrencyCode,
    decimal TotalSpent,
    int Visits,
    decimal AverageBasket,
    DateOnly? FirstVisit,
    DateOnly? LastVisit,
    IReadOnlyList<MerchantUsualItemResponse> UsualItems);

public sealed record SpendingSummaryResponse(
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutTotal,
    decimal? AverageReceipt,
    decimal? MedianReceipt,
    decimal? LargestReceipt,
    Guid? LargestReceiptId,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    decimal PreviousTotalSpent,
    int PreviousReceiptCount,
    decimal? ChangePercentage);

public sealed record SpendingTrendPointResponse(
    string Key,
    DateOnly From,
    DateOnly To,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutTotal,
    decimal? RollingThreeMonthAverage,
    decimal? RollingTwelveMonthAverage);

public sealed record SpendingTrendResponse(
    string Granularity,
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    IReadOnlyList<SpendingTrendPointResponse> Points);

public sealed record CategorySpendingSliceResponse(
    Guid? CategoryId,
    string? Key,
    string? NameSv,
    string? NameEn,
    string? IconName,
    string? ColorHex,
    decimal TotalSpent,
    int ReceiptCount,
    decimal? SharePercentage,
    decimal PreviousTotalSpent,
    int PreviousReceiptCount,
    decimal ChangeAmount,
    decimal? ChangePercentage);

public sealed record CategoryBreakdownResponse(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string? CurrencyCode,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutTotal,
    IReadOnlyList<CategorySpendingSliceResponse> Categories);

public sealed record MerchantSpendingSliceResponse(
    Guid MerchantId,
    string? Name,
    decimal TotalSpent,
    int Visits,
    decimal AverageBasket);

public sealed record NewMerchantResponse(Guid MerchantId, string? Name, DateOnly FirstVisit);

public sealed record MerchantBreakdownResponse(
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutTotal,
    int ReceiptsWithoutMerchant,
    int MerchantCount,
    IReadOnlyList<MerchantSpendingSliceResponse> Merchants,
    IReadOnlyList<NewMerchantResponse> NewMerchants,
    int NewMerchantCount);

public sealed record ItemSpendingSliceResponse(
    string NormalisedName,
    string Label,
    int TimesBought,
    decimal TotalSpent,
    decimal? FirstUnitPrice,
    decimal? LatestUnitPrice,
    decimal? PriceChangePercent);

public sealed record ItemBreakdownResponse(
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    int ItemCount,
    int LinesCounted,
    int LinesWithoutTotal,
    int LinesWithoutKey,
    int ReceiptsWithItems,
    decimal? AverageItemsPerReceipt,
    decimal? AverageItemPrice,
    IReadOnlyList<ItemSpendingSliceResponse> Items);

public sealed record ItemPricePointResponse(DateOnly Date, decimal UnitPrice);

public sealed record ItemPriceSeriesResponse(
    Guid MerchantId,
    string? Name,
    int TimesBought,
    decimal TotalSpent,
    decimal? FirstUnitPrice,
    decimal? LatestUnitPrice,
    decimal? LowestUnitPrice,
    decimal? PriceChangePercent,
    IReadOnlyList<ItemPricePointResponse> Points);

public sealed record ItemPriceHistoryResponse(
    string NormalisedName,
    string? Label,
    string? CurrencyCode,
    int TimesBought,
    decimal TotalSpent,
    int PurchasesWithoutUnitPrice,
    int PurchasesWithoutMerchant,
    DateOnly? FirstPurchase,
    DateOnly? LatestPurchase,
    decimal? FirstUnitPrice,
    decimal? LatestUnitPrice,
    decimal? LowestUnitPrice,
    decimal? HighestUnitPrice,
    decimal? PriceChangePercent,
    IReadOnlyList<ItemPriceSeriesResponse> Merchants);

public sealed record VatRateBreakdownResponse(
    decimal? Rate,
    decimal Amount,
    int ReceiptCount,
    int LineCount);

public sealed record VatInsightsResponse(
    DateOnly From,
    DateOnly To,
    bool BusinessOnly,
    string? CurrencyCode,
    decimal TotalVat,
    decimal TipTotal,
    int ReceiptCount,
    int ReceiptsWithVat,
    int ReceiptsWithBreakdown,
    int ReceiptsWithVatButNoBreakdown,
    decimal UnbrokenTaxTotal,
    IReadOnlyList<VatRateBreakdownResponse> Rates);

public sealed record PlacePinResponse(
    Guid MerchantId,
    string? Name,
    string? City,
    string? CountryCode,
    decimal Latitude,
    decimal Longitude,
    decimal TotalSpent,
    int Visits,
    DateOnly? FirstVisit,
    DateOnly? LastVisit,
    double? DistanceFromHomeKm);

public sealed record VisitedPlaceResponse(
    string City,
    string? CountryCode,
    int MerchantCount,
    int ReceiptCount,
    decimal TotalSpent,
    DateOnly? FirstVisit,
    DateOnly? LastVisit);

public sealed record DistanceBandResponse(
    string Band,
    double MinKm,
    double? MaxKm,
    int ReceiptCount,
    int MerchantCount,
    decimal TotalSpent);

public sealed record PlacesInsightsResponse(
    string? CurrencyCode,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutMerchant,
    int ReceiptsWithoutCoordinates,
    int ReceiptsWithoutCity,
    int MerchantCount,
    int MappedMerchantCount,
    IReadOnlyList<PlacePinResponse> Pins,
    IReadOnlyList<VisitedPlaceResponse> Cities,
    string HomeAvailability,
    string? UnlocatedHomeCity,
    IReadOnlyList<DistanceBandResponse> DistanceFromHome);

public sealed record TripResponse(
    string City,
    string? CountryCode,
    DateOnly StartDate,
    DateOnly EndDate,
    int ReceiptCount,
    decimal TotalSpent,
    string? CurrencyCode,
    double DistanceFromHomeKm);

public sealed record TripsInsightsResponse(
    string HomeAvailability,
    string? UnlocatedHomeCity,
    IReadOnlyList<TripResponse> Trips);

public sealed record CalendarDayResponse(
    DateOnly Date,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutTotal);

public sealed record CalendarInsightsResponse(
    int Year,
    int Month,
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    IReadOnlyList<CalendarDayResponse> Days,
    string? MostCommonWeekday,
    int? MostCommonHour,
    int ReceiptsWithoutTime,
    int DaysWithoutPurchase);

public sealed record ForecastResponse(
    int Year,
    int Month,
    DateOnly AsOf,
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    decimal SpentSoFar,
    int ReceiptCount,
    int ReceiptsWithoutTotal,
    int DaysElapsed,
    int DaysInMonth,
    decimal ProjectedTotal,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    decimal PreviousTotalSpent,
    int PreviousReceiptCount,
    decimal? ChangePercentage);

public static class InsightsEndpoints
{
    public static IEndpointRouteBuilder MapInsightsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapGet("/api/insights/merchants/{merchantId:guid}", GetMerchantAsync)
            .WithName("GetMerchantInsights")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/summary", GetSummaryAsync)
            .WithName("GetSpendingSummary")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/spending-trend", GetTrendAsync)
            .WithName("GetSpendingTrend")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/by-category", GetByCategoryAsync)
            .WithName("GetSpendingByCategory")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/by-merchant", GetByMerchantAsync)
            .WithName("GetSpendingByMerchant")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/items/top", GetTopItemsAsync)
            .WithName("GetTopItems")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/items/price-history", GetItemPriceHistoryAsync)
            .WithName("GetItemPriceHistory")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/vat", GetVatAsync)
            .WithName("GetVatInsights")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/places", GetPlacesAsync)
            .WithName("GetPlacesInsights")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/trips", GetTripsAsync)
            .WithName("GetTrips")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/calendar", GetCalendarAsync)
            .WithName("GetCalendar")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/insights/forecast", GetForecastAsync)
            .WithName("GetForecast")
            .RequireAuthorization();

        return endpoints;
    }

    internal static async Task<IResult> GetTopItemsAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? from = null,
        string? to = null,
        string? top = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseDate(from, out var wantedFrom) || !TryParseDate(to, out var wantedTo))
        {
            return MalformedQuery();
        }

        if (!TryParseCount(top, GetTopItems.DefaultTop, out var wantedTop))
        {
            return MalformedTop();
        }

        var result = await dispatcher
            .SendAsync(new GetTopItems(userId, wantedFrom, wantedTo, wantedTop), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            breakdown => TypedResults.Ok(new ItemBreakdownResponse(
                breakdown.From,
                breakdown.To,
                breakdown.CurrencyCode,
                breakdown.ItemCount,
                breakdown.LinesCounted,
                breakdown.LinesWithoutTotal,
                breakdown.LinesWithoutKey,
                breakdown.ReceiptsWithItems,
                breakdown.AverageItemsPerReceipt,
                breakdown.AverageItemPrice,
                [.. breakdown.Items.Select(static slice => new ItemSpendingSliceResponse(
                    slice.NormalisedName,
                    slice.Label,
                    slice.TimesBought,
                    slice.TotalSpent,
                    slice.FirstUnitPrice,
                    slice.LatestUnitPrice,
                    slice.PriceChangePercent))])),
            Refuse);
    }

    internal static async Task<IResult> GetItemPriceHistoryAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? normalisedName = null,
        string? merchantId = null,
        string? from = null, string? to = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseMerchant(merchantId, out var shop))
        {
            return MalformedItem();
        }

        if (!TryParseDate(from, out var wantedFrom) || !TryParseDate(to, out var wantedTo)
            || (wantedFrom is null) != (wantedTo is null) || wantedFrom > wantedTo)
        {
            return MalformedQuery();
        }

        var result = await dispatcher
            .SendAsync(
                new GetItemPriceHistory(userId, normalisedName ?? string.Empty, shop, wantedFrom, wantedTo),
                cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            history => TypedResults.Ok(new ItemPriceHistoryResponse(
                history.NormalisedName,
                history.Label,
                history.CurrencyCode,
                history.TimesBought,
                history.TotalSpent,
                history.PurchasesWithoutUnitPrice,
                history.PurchasesWithoutMerchant,
                history.FirstPurchase,
                history.LatestPurchase,
                history.FirstUnitPrice,
                history.LatestUnitPrice,
                history.LowestUnitPrice,
                history.HighestUnitPrice,
                history.PriceChangePercent,
                [.. history.Merchants.Select(static series => new ItemPriceSeriesResponse(
                    series.MerchantId.Value,
                    series.Name,
                    series.TimesBought,
                    series.TotalSpent,
                    series.FirstUnitPrice,
                    series.LatestUnitPrice,
                    series.LowestUnitPrice,
                    series.PriceChangePercent,
                    [.. series.Points.Select(static point => new ItemPricePointResponse(
                        point.Date,
                        point.UnitPrice))]))])),
            Refuse);
    }

    private static bool TryParseMerchant(string? value, out MerchantId? merchantId)
    {
        merchantId = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!Guid.TryParse(value, CultureInfo.InvariantCulture, out var parsed)
            || parsed == Guid.Empty)
        {
            return false;
        }

        merchantId = new MerchantId(parsed);

        return true;
    }

    internal static async Task<IResult> GetByMerchantAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? from = null,
        string? to = null,
        string? top = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseDate(from, out var wantedFrom) || !TryParseDate(to, out var wantedTo))
        {
            return MalformedQuery();
        }

        if (!TryParseCount(top, GetSpendingByMerchant.DefaultTop, out var wantedTop))
        {
            return MalformedTop();
        }

        var result = await dispatcher
            .SendAsync(
                new GetSpendingByMerchant(userId, wantedFrom, wantedTo, wantedTop),
                cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            breakdown => TypedResults.Ok(new MerchantBreakdownResponse(
                breakdown.From,
                breakdown.To,
                breakdown.CurrencyCode,
                breakdown.TotalSpent,
                breakdown.ReceiptCount,
                breakdown.ReceiptsWithoutTotal,
                breakdown.ReceiptsWithoutMerchant,
                breakdown.MerchantCount,
                [.. breakdown.Merchants.Select(static slice => new MerchantSpendingSliceResponse(
                    slice.MerchantId.Value,
                    slice.Name,
                    slice.TotalSpent,
                    slice.Visits,
                    slice.AverageBasket))],
                [.. breakdown.NewMerchants.Select(static shop => new NewMerchantResponse(
                    shop.MerchantId.Value,
                    shop.Name,
                    shop.FirstVisit))],
                breakdown.NewMerchantCount)),
            Refuse);
    }

    internal static async Task<IResult> GetByCategoryAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? from = null,
        string? to = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseDate(from, out var wantedFrom) || !TryParseDate(to, out var wantedTo))
        {
            return MalformedQuery();
        }

        var result = await dispatcher
            .SendAsync(new GetSpendingByCategory(userId, wantedFrom, wantedTo), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            breakdown => TypedResults.Ok(new CategoryBreakdownResponse(
                breakdown.From,
                breakdown.To,
                breakdown.PreviousFrom,
                breakdown.PreviousTo,
                breakdown.CurrencyCode,
                breakdown.TotalSpent,
                breakdown.ReceiptCount,
                breakdown.ReceiptsWithoutTotal,
                [.. breakdown.Categories.Select(static slice => new CategorySpendingSliceResponse(
                    slice.CategoryId?.Value,
                    slice.Key,
                    slice.NameSv,
                    slice.NameEn,
                    slice.IconName,
                    slice.ColorHex,
                    slice.TotalSpent,
                    slice.ReceiptCount,
                    slice.SharePercentage,
                    slice.PreviousTotalSpent,
                    slice.PreviousReceiptCount,
                    slice.ChangeAmount,
                    slice.ChangePercentage))])),
            Refuse);
    }

    internal static async Task<IResult> GetVatAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? from = null,
        string? to = null,
        string? businessOnly = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseDate(from, out var wantedFrom) || !TryParseDate(to, out var wantedTo))
        {
            return MalformedQuery();
        }

        if (!TryParseFlag(businessOnly, out var wantedBusinessOnly))
        {
            return MalformedVat();
        }

        var result = await dispatcher
            .SendAsync(
                new GetVatInsights(userId, wantedFrom, wantedTo, wantedBusinessOnly),
                cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            report => TypedResults.Ok(new VatInsightsResponse(
                report.From,
                report.To,
                report.BusinessOnly,
                report.CurrencyCode,
                report.TotalVat,
                report.TipTotal,
                report.ReceiptCount,
                report.ReceiptsWithVat,
                report.ReceiptsWithBreakdown,
                report.ReceiptsWithVatButNoBreakdown,
                report.UnbrokenTaxTotal,
                [.. report.Rates.Select(static slice => new VatRateBreakdownResponse(
                    slice.Rate,
                    slice.Amount,
                    slice.ReceiptCount,
                    slice.LineCount))])),
            Refuse);
    }

    private static bool TryParseFlag(string? value, out bool flag)
    {
        flag = false;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return bool.TryParse(value, out flag);
    }

    internal static async Task<IResult> GetPlacesAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? from = null, string? to = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseDate(from, out var wantedFrom) || !TryParseDate(to, out var wantedTo)
            || (wantedFrom is null) != (wantedTo is null) || wantedFrom > wantedTo)
        {
            return MalformedQuery();
        }

        var result = await dispatcher
            .SendAsync(new GetPlacesInsights(userId, wantedFrom, wantedTo), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            places => TypedResults.Ok(new PlacesInsightsResponse(
                places.CurrencyCode,
                places.TotalSpent,
                places.ReceiptCount,
                places.ReceiptsWithoutMerchant,
                places.ReceiptsWithoutCoordinates,
                places.ReceiptsWithoutCity,
                places.MerchantCount,
                places.MappedMerchantCount,
                [
                    .. places.Pins.Select(static pin => new PlacePinResponse(
                        pin.MerchantId.Value,
                        pin.Name,
                        pin.City,
                        pin.CountryCode,
                        pin.Latitude,
                        pin.Longitude,
                        pin.TotalSpent,
                        pin.Visits,
                        pin.FirstVisit,
                        pin.LastVisit,
                        pin.DistanceFromHomeKm)),
                ],
                [
                    .. places.Cities.Select(static city => new VisitedPlaceResponse(
                        city.City,
                        city.CountryCode,
                        city.MerchantCount,
                        city.ReceiptCount,
                        city.TotalSpent,
                        city.FirstVisit,
                        city.LastVisit)),
                ],
                HomeAvailabilityWord(places.HomeAvailability),
                places.UnlocatedHomeCity,
                [
                    .. places.DistanceFromHome.Select(static band => new DistanceBandResponse(
                        DistanceBandWord(band.Band),
                        band.MinKm,
                        band.MaxKm,
                        band.ReceiptCount,
                        band.MerchantCount,
                        band.TotalSpent)),
                ])),
            Refuse);
    }

    internal static async Task<IResult> GetTripsAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? from = null, string? to = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseDate(from, out var wantedFrom) || !TryParseDate(to, out var wantedTo)
            || (wantedFrom is null) != (wantedTo is null) || wantedFrom > wantedTo)
        {
            return MalformedQuery();
        }

        var result = await dispatcher
            .SendAsync(new GetTrips(userId, wantedFrom, wantedTo), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            trips => TypedResults.Ok(new TripsInsightsResponse(
                HomeAvailabilityWord(trips.HomeAvailability),
                trips.UnlocatedHomeCity,
                [
                    .. trips.Trips.Select(static trip => new TripResponse(
                        trip.City,
                        trip.CountryCode,
                        trip.StartDate,
                        trip.EndDate,
                        trip.ReceiptCount,
                        trip.TotalSpent,
                        trip.CurrencyCode,
                        trip.DistanceFromHomeKm)),
                ])),
            Refuse);
    }

    internal static async Task<IResult> GetCalendarAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? year = null,
        string? month = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseYearOrMonth(year, out var wantedYear) || !TryParseYearOrMonth(month, out var wantedMonth))
        {
            return MalformedCalendar();
        }

        var result = await dispatcher
            .SendAsync(new GetCalendar(userId, wantedYear, wantedMonth), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            calendar => TypedResults.Ok(new CalendarInsightsResponse(
                calendar.Year,
                calendar.Month,
                calendar.From,
                calendar.To,
                calendar.CurrencyCode,
                [.. calendar.Days.Select(static day => new CalendarDayResponse(
                    day.Date,
                    day.TotalSpent,
                    day.ReceiptCount,
                    day.ReceiptsWithoutTotal))],
                calendar.MostCommonWeekday?.ToString().ToLowerInvariant(),
                calendar.MostCommonHour,
                calendar.ReceiptsWithoutTime,
                calendar.DaysWithoutPurchase)),
            Refuse);
    }

    internal static async Task<IResult> GetForecastAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        var result = await dispatcher
            .SendAsync(new GetForecast(userId), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            forecast => TypedResults.Ok(new ForecastResponse(
                forecast.Year,
                forecast.Month,
                forecast.AsOf,
                forecast.From,
                forecast.To,
                forecast.CurrencyCode,
                forecast.SpentSoFar,
                forecast.ReceiptCount,
                forecast.ReceiptsWithoutTotal,
                forecast.DaysElapsed,
                forecast.DaysInMonth,
                forecast.ProjectedTotal,
                forecast.PreviousFrom,
                forecast.PreviousTo,
                forecast.PreviousTotalSpent,
                forecast.PreviousReceiptCount,
                forecast.ChangePercentage)),
            Refuse);
    }

    private static bool TryParseYearOrMonth(string? value, out int? parsed)
    {
        parsed = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            return false;
        }

        parsed = number;

        return true;
    }

    private static IResult MalformedCalendar() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a calendar month",
        "year and month must be whole numbers, and must be given together.",
        "validation.failed");

    private static string HomeAvailabilityWord(HomeCityAvailability availability) => availability switch
    {
        HomeCityAvailability.Available => "available",
        HomeCityAvailability.NotSet => "notSet",
        HomeCityAvailability.NotYetLocated => "notYetLocated",
        _ => "notSet",
    };

    private static string DistanceBandWord(DistanceBand band) => band switch
    {
        DistanceBand.HomeArea => "homeArea",
        DistanceBand.Nearby => "nearby",
        DistanceBand.Regional => "regional",
        DistanceBand.FarAfield => "farAfield",
        _ => band.ToString(),
    };

    internal static async Task<IResult> GetTrendAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? granularity = null,
        string? months = null,
        string? end = null,
        string? start = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseGranularity(granularity, out var wanted)
            || !TryParseCount(months, GetSpendingTrend.DefaultPeriods, out var periods)
            || !TryParseDate(end, out var endDate)
            || !TryParseDate(start, out var startDate))
        {
            return MalformedTrend();
        }

        var result = await dispatcher
            .SendAsync(new GetSpendingTrend(userId, wanted, periods, endDate, startDate), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            trend => TypedResults.Ok(new SpendingTrendResponse(
                trend.Granularity.ToString().ToLowerInvariant(),
                trend.From,
                trend.To,
                trend.CurrencyCode,
                [.. trend.Points.Select(static point => new SpendingTrendPointResponse(
                    point.Key,
                    point.From,
                    point.To,
                    point.TotalSpent,
                    point.ReceiptCount,
                    point.ReceiptsWithoutTotal,
                    point.RollingThreeMonthAverage,
                    point.RollingTwelveMonthAverage))])),
            Refuse);
    }

    private static bool TryParseGranularity(string? value, out TrendGranularity granularity)
    {
        granularity = GetSpendingTrend.DefaultGranularity;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        foreach (var candidate in Enum.GetValues<TrendGranularity>())
        {
            if (string.Equals(value, candidate.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                granularity = candidate;

                return true;
            }
        }

        return false;
    }

    private static bool TryParseCount(string? value, int whenAbsent, out int count)
    {
        count = whenAbsent;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return int.TryParse(
            value,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out count);
    }

    internal static async Task<IResult> GetSummaryAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? from = null,
        string? to = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseDate(from, out var wantedFrom) || !TryParseDate(to, out var wantedTo))
        {
            return MalformedQuery();
        }

        var result = await dispatcher
            .SendAsync(new GetSpendingSummary(userId, wantedFrom, wantedTo), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            summary => TypedResults.Ok(new SpendingSummaryResponse(
                summary.From,
                summary.To,
                summary.CurrencyCode,
                summary.TotalSpent,
                summary.ReceiptCount,
                summary.ReceiptsWithoutTotal,
                summary.AverageReceipt,
                summary.MedianReceipt,
                summary.LargestReceipt,
                summary.LargestReceiptId?.Value,
                summary.PreviousFrom,
                summary.PreviousTo,
                summary.PreviousTotalSpent,
                summary.PreviousReceiptCount,
                summary.ChangePercentage)),
            Refuse);
    }

    private static bool TryParseDate(string? value, out DateOnly? date)
    {
        date = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!DateOnly.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed))
        {
            return false;
        }

        date = parsed;

        return true;
    }

    internal static async Task<IResult> GetMerchantAsync(
        Guid merchantId,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? from = null, string? to = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (merchantId == Guid.Empty)
        {
            return NotFoundMerchant();
        }

        if (!TryParseDate(from, out var wantedFrom) || !TryParseDate(to, out var wantedTo)
            || (wantedFrom is null) != (wantedTo is null) || wantedFrom > wantedTo)
        {
            return MalformedQuery();
        }

        var result = await dispatcher
            .SendAsync(new GetMerchantSpending(userId, new MerchantId(merchantId), wantedFrom, wantedTo), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            merchant => TypedResults.Ok(new MerchantInsightsResponse(
                merchant.MerchantId,
                merchant.Name,
                merchant.Address,
                merchant.PostalCode,
                merchant.City,
                merchant.CountryCode,
                merchant.CurrencyCode,
                merchant.TotalSpent,
                merchant.Visits,
                merchant.AverageBasket,
                merchant.FirstVisit,
                merchant.LastVisit,
                [.. merchant.UsualItems.Select(static item => new MerchantUsualItemResponse(
                    item.Description,
                    item.TimesBought,
                    item.LastPrice))])),
            Refuse);
    }

    private static IResult Refuse(Error error)
    {
        if (error == MerchantErrors.NotFound)
        {
            return NotFoundMerchant();
        }

        return Problem(
            StatusCodes.Status400BadRequest,
            "Insight could not be read",
            "Kvitton could not answer that request.",
            error.Code);
    }

    private static IResult NotFoundMerchant() => Problem(
        StatusCodes.Status404NotFound,
        "No such merchant",
        "Kvitton has no spending at that merchant for this account.",
        MerchantErrors.NotFound.Code);

    private static IResult MalformedQuery() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a period",
        "from and to must be dates written as yyyy-MM-dd.",
        "validation.failed");

    private static IResult MalformedTrend() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a trend",
        "granularity must be week, month or year, and months must be a whole number.",
        "validation.failed");

    private static IResult MalformedTop() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a top list",
        "top must be a whole number.",
        "validation.failed");

    private static IResult MalformedItem() => Problem(
        StatusCodes.Status400BadRequest,
        "Not an item",
        "normalisedName is required, and merchantId must be a merchant id when given.",
        "validation.failed");

    private static IResult MalformedVat() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a VAT report",
        "businessOnly must be true or false.",
        "validation.failed");

    private static IResult Unidentified() => Problem(
        StatusCodes.Status401Unauthorized,
        "Invalid credentials",
        "That token does not identify an account.",
        "auth.invalid_credentials");

    private static IResult Problem(int statusCode, string title, string detail, string errorCode) =>
        TypedResults.Problem(
            title: title,
            detail: detail,
            statusCode: statusCode,
            extensions: new Dictionary<string, object?>
            {
                ["errorCode"] = errorCode,
            });
}
