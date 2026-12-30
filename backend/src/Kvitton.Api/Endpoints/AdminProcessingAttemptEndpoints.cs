using System.Globalization;
using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;

namespace Kvitton.Api.Endpoints;

public sealed record AdminProcessingAttemptListResponse(
    IReadOnlyList<AdminProcessingAttemptResponse> Attempts,
    int Page,
    int PageSize,
    int TotalCount,
    AdminProcessingLogSummaryResponse Summary);

public sealed record AdminProcessingAttemptResponse(
    Guid ReceiptId,
    int AttemptNumber,
    string Outcome,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? FinishedAtUtc,
    int? DurationMs,
    string? ProviderOperationId,
    string? ErrorCode,
    Guid? QuotaReservationId);

public sealed record AdminProcessingLogSummaryResponse(
    int WindowAttempts,
    int Succeeded,
    int QuotaExhausted,
    int TechnicalFailures,
    decimal? SuccessRatePercent);

public static class AdminProcessingAttemptEndpoints
{
    public static IEndpointRouteBuilder MapAdminProcessingAttemptEndpoints(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/processing-attempts", ListAsync).WithName("ListAdminProcessingAttempts");

        return admin;
    }

    internal static async Task<IResult> ListAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? outcome = null,
        string? receiptId = null,
        string? from = null,
        string? to = null,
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

        if (!TryParseOutcome(outcome, out var wantedOutcome) ||
            !TryParseReceipt(receiptId, out var wantedReceipt) ||
            !TryParseDay(from, dayAfter: false, out var wantedFrom) ||
            !TryParseDay(to, dayAfter: true, out var wantedTo) ||
            !TryParseOrder(order, out var wantedOrder) ||
            !TryParseCount(page, 1, out var wantedPage) ||
            !TryParseCount(pageSize, ListAdminProcessingAttempts.DefaultPageSize, out var wantedPageSize))
        {
            return MalformedQuery();
        }

        var result = await dispatcher.SendAsync(
            new ListAdminProcessingAttempts(
                wantedOutcome,
                wantedReceipt,
                wantedFrom,
                wantedTo,
                wantedOrder,
                wantedPage,
                wantedPageSize),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            view => TypedResults.Ok(new AdminProcessingAttemptListResponse(
                [.. view.Attempts.Select(ToRow)],
                wantedPage,
                wantedPageSize,
                view.TotalCount,
                new AdminProcessingLogSummaryResponse(
                    view.Summary.WindowAttempts,
                    view.Summary.Succeeded,
                    view.Summary.QuotaExhausted,
                    view.Summary.TechnicalFailures,
                    view.Summary.SuccessRatePercent))),
            Refuse);
    }

    private static AdminProcessingAttemptResponse ToRow(AdminProcessingAttemptRow row) => new(
        row.ReceiptId.Value,
        row.AttemptNumber,
        row.Outcome.ToString(),
        row.StartedAtUtc,
        row.FinishedAtUtc,
        row.DurationMs,
        row.ProviderOperationId,
        row.ErrorCode,
        row.QuotaReservationId);

    private static bool TryParseOutcome(string? value, out ProcessingAttemptOutcome? outcome)
    {
        outcome = null;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (Enum.TryParse<ProcessingAttemptOutcome>(value, ignoreCase: true, out var parsed)
            && Enum.IsDefined(parsed))
        {
            outcome = parsed;

            return true;
        }

        return false;
    }

    private static bool TryParseReceipt(string? value, out Guid? receiptId)
    {
        receiptId = null;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (Guid.TryParse(value, out var parsed) && parsed != Guid.Empty)
        {
            receiptId = parsed;

            return true;
        }

        return false;
    }

    private static bool TryParseDay(string? value, bool dayAfter, out DateTimeOffset? instant)
    {
        instant = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!DateOnly.TryParseExact(
                value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var day))
        {
            return false;
        }

        var date = dayAfter ? day.AddDays(1) : day;
        instant = new DateTimeOffset(date, TimeOnly.MinValue, TimeSpan.Zero);

        return true;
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

    private static IResult Refuse(Error error) => TypedResults.Problem(
        title: "Request could not be answered",
        detail: "Kvitton could not answer that request.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });

    private static IResult MalformedQuery() => TypedResults.Problem(
        title: "Not a processing-log query",
        detail: "outcome must be one of the attempt outcomes, receiptId must be a GUID, from and to "
            + "must be yyyy-MM-dd dates with from no later than to, order must be newest or oldest, "
            + "and page and pageSize must be whole numbers.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "validation.failed" });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
