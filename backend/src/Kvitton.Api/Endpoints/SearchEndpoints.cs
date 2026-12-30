using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Application.Search;

namespace Kvitton.Api.Endpoints;

public sealed record MerchantSearchHitResponse(
    Guid MerchantId,
    string Name,
    string? City,
    int Visits,
    decimal TotalSpent,
    string? CurrencyCode,
    DateOnly? LastVisit);

public sealed record ItemSearchHitResponse(
    Guid ReceiptId,
    string Description,
    string? MerchantName,
    DateOnly? Date,
    decimal? UnitPrice,
    decimal? TotalPrice,
    string? CurrencyCode);

public sealed record ReceiptSearchHitResponse(
    Guid ReceiptId,
    string? MerchantName,
    string Status,
    DateOnly? Date,
    decimal Total,
    string? CurrencyCode);

public sealed record SearchResponse(
    string Query,
    IReadOnlyList<MerchantSearchHitResponse> Merchants,
    bool MoreMerchants,
    IReadOnlyList<ItemSearchHitResponse> Items,
    bool MoreItems,
    IReadOnlyList<ReceiptSearchHitResponse> Receipts,
    bool MoreReceipts);

public static class SearchEndpoints
{
    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapGet("/api/search", SearchAsync)
            .WithName("Search")
            .RequireAuthorization();

        return endpoints;
    }

    internal static async Task<IResult> SearchAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? q = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        var result = await dispatcher
            .SendAsync(new SearchReceipts(userId, q ?? string.Empty), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            results => TypedResults.Ok(new SearchResponse(
                results.Query,
                [.. results.Merchants.Select(static hit => new MerchantSearchHitResponse(
                    hit.MerchantId,
                    hit.Name,
                    hit.City,
                    hit.Visits,
                    hit.TotalSpent,
                    hit.CurrencyCode,
                    hit.LastVisit))],
                results.MoreMerchants,
                [.. results.Items.Select(static hit => new ItemSearchHitResponse(
                    hit.ReceiptId,
                    hit.Description,
                    hit.MerchantName,
                    hit.Date,
                    hit.UnitPrice,
                    hit.TotalPrice,
                    hit.CurrencyCode))],
                results.MoreItems,
                [.. results.Receipts.Select(static hit => new ReceiptSearchHitResponse(
                    hit.ReceiptId,
                    hit.MerchantName,
                    hit.Status.ToString(),
                    hit.Date,
                    hit.Total,
                    hit.CurrencyCode))],
                results.MoreReceipts)),
            Refuse);
    }

    private static IResult Refuse(Error error) => Problem(
        StatusCodes.Status400BadRequest,
        "Not a search",
        "q must be a search term between "
            + $"{SearchReceipts.MinQueryLength} and {SearchReceipts.MaxQueryLength} characters.",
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
