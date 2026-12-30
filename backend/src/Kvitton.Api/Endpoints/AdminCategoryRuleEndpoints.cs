using System.Globalization;
using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Domain.Categories;

namespace Kvitton.Api.Endpoints;

public sealed record AdminCategoryRuleListResponse(
    IReadOnlyList<AdminCategoryRuleResponse> Rules,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record AdminCategoryRuleResponse(
    Guid Id,
    Guid CategoryId,
    string CategoryNameSv,
    string CategoryNameEn,
    string MatchType,
    string Pattern,
    int Priority,
    int TimesApplied,
    DateTimeOffset CreatedAtUtc);

public sealed record SaveAdminCategoryRuleRequest(
    Guid? CategoryId,
    string? MatchType,
    string? Pattern,
    int? Priority);

public sealed record AdminCategoryRuleSummaryResponse(
    Guid Id,
    Guid CategoryId,
    string MatchType,
    string Pattern,
    int Priority,
    int TimesApplied,
    DateTimeOffset CreatedAtUtc);

public static class AdminCategoryRuleEndpoints
{
    public static IEndpointRouteBuilder MapAdminCategoryRuleEndpoints(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/rules", ListAsync).WithName("ListAdminCategoryRules");
        admin.MapPost("/rules", CreateAsync).WithName("CreateAdminCategoryRule");
        admin.MapPut("/rules/{id:guid}", UpdateAsync).WithName("UpdateAdminCategoryRule");
        admin.MapDelete("/rules/{id:guid}", DeleteAsync).WithName("DeleteAdminCategoryRule");

        return admin;
    }

    internal static async Task<IResult> ListAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? categoryId = null,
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

        if (!TryParseCategoryId(categoryId, out var wantedCategory) ||
            !TryParseCount(page, 1, out var wantedPage) ||
            !TryParseCount(pageSize, ListAdminCategoryRules.DefaultPageSize, out var wantedPageSize))
        {
            return MalformedQuery();
        }

        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var result = await dispatcher.SendAsync(
            new ListAdminCategoryRules(wantedCategory, term, wantedPage, wantedPageSize),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            listed => TypedResults.Ok(new AdminCategoryRuleListResponse(
                [.. listed.Rows.Select(ToResponse)],
                wantedPage,
                wantedPageSize,
                listed.TotalCount)),
            Refuse);
    }

    internal static async Task<IResult> CreateAsync(
        SaveAdminCategoryRuleRequest? request,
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

        if (request?.CategoryId is not { } categoryId || categoryId == Guid.Empty ||
            !TryParseMatchType(request.MatchType, out var matchType))
        {
            return MalformedRule();
        }

        var result = await dispatcher.SendAsync(
            new CreateAdminCategoryRule(
                adminId,
                adminEmail,
                DescribeCaller(httpContext),
                new CategoryId(categoryId),
                matchType,
                request.Pattern ?? string.Empty,
                request.Priority ?? 0),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            created => TypedResults.Created(
                $"/api/admin/rules/{created.Id}",
                ToSummaryResponse(created)),
            Refuse);
    }

    internal static async Task<IResult> UpdateAsync(
        Guid id,
        SaveAdminCategoryRuleRequest? request,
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
            return NotFoundRule();
        }

        if (request?.CategoryId is not { } categoryId || categoryId == Guid.Empty ||
            !TryParseMatchType(request.MatchType, out var matchType))
        {
            return MalformedRule();
        }

        var result = await dispatcher.SendAsync(
            new UpdateAdminCategoryRule(
                adminId,
                adminEmail,
                DescribeCaller(httpContext),
                new CategoryRuleId(id),
                new CategoryId(categoryId),
                matchType,
                request.Pattern ?? string.Empty,
                request.Priority ?? 0),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            updated => TypedResults.Ok(ToSummaryResponse(updated)),
            Refuse);
    }

    internal static async Task<IResult> DeleteAsync(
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
            return NotFoundRule();
        }

        var result = await dispatcher.SendAsync(
            new DeleteAdminCategoryRule(
                adminId,
                adminEmail,
                DescribeCaller(httpContext),
                new CategoryRuleId(id)),
            cancellationToken).ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    private static AdminCategoryRuleResponse ToResponse(AdminCategoryRuleRow row) => new(
        row.Id.Value,
        row.CategoryId.Value,
        row.CategoryNameSv,
        row.CategoryNameEn,
        row.MatchType.ToString(),
        row.Pattern,
        row.Priority,
        row.TimesApplied,
        row.CreatedAtUtc);

    private static AdminCategoryRuleSummaryResponse ToSummaryResponse(AdminCategoryRuleSummary summary) => new(
        summary.Id,
        summary.CategoryId,
        summary.MatchType.ToString(),
        summary.Pattern,
        summary.Priority,
        summary.TimesApplied,
        summary.CreatedAtUtc);

    private static string DescribeCaller(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static bool TryParseCategoryId(string? value, out CategoryId? categoryId)
    {
        categoryId = null;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (!Guid.TryParse(value, out var guid) || guid == Guid.Empty)
        {
            return false;
        }

        categoryId = new CategoryId(guid);

        return true;
    }

    private static bool TryParseCount(string? value, int fallback, out int count)
    {
        count = fallback;

        return string.IsNullOrEmpty(value)
            || int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out count);
    }

    private static bool TryParseMatchType(string? value, out CategoryRuleMatchType matchType) =>
        Enum.TryParse(value, ignoreCase: true, out matchType)
        && Enum.IsDefined(matchType);

    private static IResult Refuse(Error error)
    {
        if (error == AdminErrors.RuleNotFound)
        {
            return NotFoundRule();
        }

        if (error == AdminErrors.CategoryNotFound)
        {
            return TypedResults.Problem(
                title: "No such category",
                detail: "Kvitton has no system category with that id.",
                statusCode: StatusCodes.Status404NotFound,
                extensions: new Dictionary<string, object?>
                {
                    ["errorCode"] = AdminErrors.CategoryNotFound.Code,
                });
        }

        return TypedResults.Problem(
            title: "Request could not be answered",
            detail: "Kvitton could not answer that request.",
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });
    }

    private static IResult NotFoundRule() => TypedResults.Problem(
        title: "No such rule",
        detail: "Kvitton has no system rule with that id.",
        statusCode: StatusCodes.Status404NotFound,
        extensions: new Dictionary<string, object?>
        {
            ["errorCode"] = AdminErrors.RuleNotFound.Code,
        });

    private static IResult MalformedQuery() => TypedResults.Problem(
        title: "Not a rule query",
        detail: "categoryId must be a valid id, and page and pageSize must be whole numbers.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "validation.failed" });

    private static IResult MalformedRule() => TypedResults.Problem(
        title: "Not a rule",
        detail: "categoryId must be a valid id and matchType must be a recognised match type.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "validation.failed" });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
