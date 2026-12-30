using System.Globalization;
using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Domain.Merchants;

namespace Kvitton.Api.Endpoints;

public sealed record AdminMerchantListResponse(
    IReadOnlyList<AdminMerchantSummaryResponse> Merchants,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record AdminMerchantSummaryResponse(
    Guid Id,
    string CanonicalName,
    string NormalisedKey,
    string? Address,
    string? PostalCode,
    string? City,
    string? CountryCode,
    string GeocodeStatus,
    decimal? Latitude,
    decimal? Longitude,
    DateTimeOffset? GeocodedAtUtc,
    Guid? DefaultCategoryId,
    DateTimeOffset CreatedAtUtc,
    int ReceiptCount);

public sealed record CorrectMerchantAddressRequest(
    string? Street,
    string? PostalCode,
    string? City,
    string? CountryCode);

public sealed record MergeMerchantsRequest(Guid? SurvivorId, Guid? DuplicateId);

public sealed record MerchantMergeResponse(
    Guid SurvivorId,
    int ReceiptsRepointed,
    int RulesRepointed);

public static class AdminMerchantEndpoints
{
    public static IEndpointRouteBuilder MapAdminMerchantEndpoints(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/merchants", ListAsync).WithName("ListAdminMerchants");
        admin.MapPut("/merchants/{id:guid}", CorrectAddressAsync).WithName("CorrectMerchantAddress");
        admin.MapPost("/merchants/merge", MergeAsync).WithName("MergeMerchants");

        return admin;
    }

    internal static async Task<IResult> ListAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? geocoding = null,
        string? search = null,
        string? page = null,
        string? pageSize = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is null)
        {
            return Unidentified();
        }

        if (!TryParseFilter(geocoding, out var filter) ||
            !TryParseCount(page, 1, out var wantedPage) ||
            !TryParseCount(pageSize, ListAdminMerchants.DefaultPageSize, out var wantedPageSize))
        {
            return MalformedQuery();
        }

        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var result = await dispatcher.SendAsync(
            new ListAdminMerchants(filter, term, wantedPage, wantedPageSize),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            listed => TypedResults.Ok(new AdminMerchantListResponse(
                [.. listed.Rows.Select(ToSummary)],
                wantedPage,
                wantedPageSize,
                listed.TotalCount)),
            Refuse);
    }

    internal static async Task<IResult> CorrectAddressAsync(
        Guid id,
        CorrectMerchantAddressRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(httpContext);

        if (currentUser.UserId is not { } adminId || currentUser.Email is not { } adminEmail)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundMerchant();
        }

        var result = await dispatcher.SendAsync(
            new CorrectMerchantAddress(
                adminId,
                adminEmail,
                DescribeCaller(httpContext),
                new MerchantId(id),
                request?.Street,
                request?.PostalCode,
                request?.City,
                request?.CountryCode),
            cancellationToken).ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    internal static async Task<IResult> MergeAsync(
        MergeMerchantsRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(httpContext);

        if (currentUser.UserId is not { } adminId || currentUser.Email is not { } adminEmail)
        {
            return Unidentified();
        }

        if (request?.SurvivorId is not { } survivorId || survivorId == Guid.Empty ||
            request.DuplicateId is not { } duplicateId || duplicateId == Guid.Empty)
        {
            return MalformedMerge();
        }

        var result = await dispatcher.SendAsync(
            new MergeMerchants(
                adminId,
                adminEmail,
                DescribeCaller(httpContext),
                new MerchantId(survivorId),
                new MerchantId(duplicateId)),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            merged => TypedResults.Ok(new MerchantMergeResponse(
                merged.SurvivorId,
                merged.ReceiptsRepointed,
                merged.RulesRepointed)),
            Refuse);
    }

    private static AdminMerchantSummaryResponse ToSummary(AdminMerchantRow row) => new(
        row.Id.Value,
        row.CanonicalName,
        row.NormalisedKey,
        row.Address,
        row.PostalCode,
        row.City,
        row.CountryCode,
        row.GeocodeStatus.ToString(),
        row.Latitude,
        row.Longitude,
        row.GeocodedAtUtc,
        row.DefaultCategoryId,
        row.CreatedAtUtc,
        row.ReceiptCount);

    private static string DescribeCaller(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static bool TryParseFilter(string? value, out AdminMerchantFilter filter)
    {
        filter = AdminMerchantFilter.All;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (string.Equals(value, "failed", StringComparison.OrdinalIgnoreCase))
        {
            filter = AdminMerchantFilter.GeocodingFailures;

            return true;
        }

        return false;
    }

    private static bool TryParseCount(string? value, int fallback, out int count)
    {
        count = fallback;

        return string.IsNullOrEmpty(value)
            || int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out count);
    }

    private static IResult Refuse(Error error)
    {
        if (error == AdminErrors.MerchantNotFound)
        {
            return NotFoundMerchant();
        }

        return TypedResults.Problem(
            title: "Request could not be answered",
            detail: "Kvitton could not answer that request.",
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });
    }

    private static IResult NotFoundMerchant() => TypedResults.Problem(
        title: "No such merchant",
        detail: "Kvitton has no merchant with that id.",
        statusCode: StatusCodes.Status404NotFound,
        extensions: new Dictionary<string, object?>
        {
            ["errorCode"] = AdminErrors.MerchantNotFound.Code,
        });

    private static IResult MalformedQuery() => TypedResults.Problem(
        title: "Not a merchant query",
        detail: "geocoding must be failed or absent, and page and pageSize must be whole numbers.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "validation.failed" });

    private static IResult MalformedMerge() => TypedResults.Problem(
        title: "Not a merge request",
        detail: "survivorId and duplicateId must both be present, be valid GUIDs, and differ.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "validation.failed" });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
