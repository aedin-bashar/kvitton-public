using System.Globalization;
using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Endpoints;

public sealed record AdminReceiptListResponse(
    IReadOnlyList<AdminReceiptSummaryResponse> Receipts,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record AdminReceiptSummaryResponse(
    Guid Id,
    Guid UserId,
    string Email,
    string Status,
    string? WaitingReason,
    string? FailureReason,
    DateTimeOffset? NextAutomaticRetryAtUtc,
    DateTimeOffset? LastProcessingAttemptAtUtc,
    int ProcessingAttemptCount,
    string? MerchantName,
    decimal? TotalAmount,
    string? CurrencyCode,
    DateOnly? TransactionDate,
    DateTimeOffset UploadedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public static class AdminReceiptEndpoints
{
    public static IEndpointRouteBuilder MapAdminReceiptEndpoints(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/receipts", ListAsync).WithName("ListAdminReceipts");
        admin.MapPost("/receipts/{id:guid}/requeue", RequeueAsync).WithName("RequeueReceipt");

        return admin;
    }

    internal static async Task<IResult> ListAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? status = null,
        string? userId = null,
        string? order = null,
        string? page = null,
        string? pageSize = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is null)
        {
            return Unidentified();
        }

        if (!ReceiptEndpoints.TryParseStatus(status, out var wantedStatus) ||
            !TryParseOwner(userId, out var wantedOwner) ||
            !TryParseOrder(order, out var wantedOrder) ||
            !TryParseCount(page, 1, out var wantedPage) ||
            !TryParseCount(pageSize, ListAdminReceipts.DefaultPageSize, out var wantedPageSize))
        {
            return MalformedQuery();
        }

        var result = await dispatcher.SendAsync(
            new ListAdminReceipts(
                wantedStatus,
                wantedOwner,
                wantedOrder,
                wantedPage,
                wantedPageSize),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            listed => TypedResults.Ok(new AdminReceiptListResponse(
                [.. listed.Rows.Select(ToSummary)],
                wantedPage,
                wantedPageSize,
                listed.TotalCount)),
            Refuse);
    }

    internal static async Task<IResult> RequeueAsync(
        Guid id,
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
            return NotFoundReceipt();
        }

        var result = await dispatcher.SendAsync(
            new RequeueReceipt(adminId, adminEmail, DescribeCaller(httpContext), new ReceiptId(id)),
            cancellationToken).ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    private static AdminReceiptSummaryResponse ToSummary(AdminReceiptRow row) => new(
        row.ReceiptId.Value,
        row.UserId,
        row.Email,
        row.Status.ToString(),
        row.WaitingReason?.ToString(),
        row.FailureReason?.ToString(),
        row.NextAutomaticRetryAtUtc,
        row.LastProcessingAttemptAtUtc,
        row.ProcessingAttemptCount,
        row.MerchantName,
        row.TotalAmount,
        row.CurrencyCode,
        row.TransactionDate,
        row.UploadedAtUtc,
        row.UpdatedAtUtc);

    private static string DescribeCaller(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static bool TryParseOwner(string? value, out Guid? userId)
    {
        userId = null;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (Guid.TryParse(value, out var parsed) && parsed != Guid.Empty)
        {
            userId = parsed;

            return true;
        }

        return false;
    }

    private static bool TryParseOrder(string? value, out ReceiptListOrder order)
    {
        order = ReceiptListOrder.NewestFirst;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (string.Equals(value, "newest", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(value, "oldest", StringComparison.OrdinalIgnoreCase))
        {
            order = ReceiptListOrder.OldestFirst;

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
        if (error == AdminErrors.ReceiptNotFound)
        {
            return NotFoundReceipt();
        }

        if (error == ReceiptErrors.InvalidState)
        {
            return TypedResults.Problem(
                title: "Receipt cannot be requeued",
                detail: "That receipt is not failed or waiting for quota, so there is nothing to "
                    + "send back to the queue. A receipt stuck in processing is recovered "
                    + "automatically.",
                statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });
        }

        return TypedResults.Problem(
            title: "Request could not be answered",
            detail: "Kvitton could not answer that request.",
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });
    }

    private static IResult NotFoundReceipt() => TypedResults.Problem(
        title: "No such receipt",
        detail: "Kvitton has no receipt with that id.",
        statusCode: StatusCodes.Status404NotFound,
        extensions: new Dictionary<string, object?>
        {
            ["errorCode"] = AdminErrors.ReceiptNotFound.Code,
        });

    private static IResult MalformedQuery() => TypedResults.Problem(
        title: "Not a receipt query",
        detail: "status must be one of the pipeline states, userId must be a GUID, order must be "
            + "newest or oldest, and page and pageSize must be whole numbers.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "validation.failed" });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
