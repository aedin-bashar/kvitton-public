using System.Globalization;
using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Endpoints;

public sealed record AdminAuditListResponse(
    IReadOnlyList<AdminAuditEntryResponse> Entries,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record AdminAuditEntryResponse(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    string ActorEmail,
    string Action,
    string TargetType,
    string TargetId,
    string Detail,
    string? IpAddress);

public static class AdminAuditEndpoints
{
    public static IEndpointRouteBuilder MapAdminAuditEndpoint(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/audit", ListAsync).WithName("ListAdminAudit");

        return admin;
    }

    internal static async Task<IResult> ListAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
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

        if (!TryParseCount(page, 1, out var wantedPage) ||
            !TryParseCount(pageSize, GetAdminAudit.DefaultPageSize, out var wantedPageSize))
        {
            return MalformedQuery();
        }

        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var result = await dispatcher
            .SendAsync(new GetAdminAudit(term, wantedPage, wantedPageSize), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            listed => TypedResults.Ok(new AdminAuditListResponse(
                [.. listed.Rows.Select(static row => new AdminAuditEntryResponse(
                    row.Id,
                    row.OccurredAtUtc,
                    row.ActorEmail,
                    row.Action,
                    row.TargetType,
                    row.TargetId,
                    row.Detail,
                    row.IpAddress))],
                wantedPage,
                wantedPageSize,
                listed.TotalCount)),
            Refuse);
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
        title: "Not an audit query",
        detail: "page and pageSize must be whole numbers.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "validation.failed" });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
