using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Domain.Categories;

namespace Kvitton.Api.Endpoints;

public sealed record AdminCategoryResponse(
    Guid Id,
    string Key,
    string NameSv,
    string NameEn,
    string IconName,
    string ColorHex,
    int SortOrder,
    bool IsActive);

public sealed record UpdateAdminCategoryRequest(
    string? NameSv,
    string? NameEn,
    string? IconName,
    string? ColorHex,
    bool? IsActive);

public static class AdminCategoryEndpoints
{
    public static IEndpointRouteBuilder MapAdminCategoryEndpoints(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/categories", ListAsync).WithName("ListAdminCategories");
        admin.MapPut("/categories/{id:guid}", UpdateAsync).WithName("UpdateAdminCategory");

        return admin;
    }

    internal static async Task<IResult> ListAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is null)
        {
            return Unidentified();
        }

        var result = await dispatcher
            .SendAsync(new ListAdminCategories(), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            categories => TypedResults.Ok(categories.Select(ToResponse).ToArray()),
            Refuse);
    }

    internal static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateAdminCategoryRequest? request,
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
            return NotFoundCategory();
        }

        var result = await dispatcher.SendAsync(
            new UpdateAdminCategory(
                adminId,
                adminEmail,
                DescribeCaller(httpContext),
                new CategoryId(id),
                request?.NameSv ?? string.Empty,
                request?.NameEn ?? string.Empty,
                request?.IconName ?? string.Empty,
                request?.ColorHex ?? string.Empty,
                request?.IsActive ?? true),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            summary => TypedResults.Ok(ToResponse(summary)),
            Refuse);
    }

    private static string DescribeCaller(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static AdminCategoryResponse ToResponse(AdminCategorySummary category) => new(
        category.Id,
        category.Key,
        category.NameSv,
        category.NameEn,
        category.IconName,
        category.ColorHex,
        category.SortOrder,
        category.IsActive);

    private static IResult Refuse(Error error)
    {
        if (error == AdminErrors.CategoryNotFound)
        {
            return NotFoundCategory();
        }

        return TypedResults.Problem(
            title: "Category could not be saved",
            detail: "Send a name in both languages, an icon, and a colour as '#rrggbb'.",
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });
    }

    private static IResult NotFoundCategory() => TypedResults.Problem(
        title: "No such category",
        detail: "Kvitton has no system category with that id.",
        statusCode: StatusCodes.Status404NotFound,
        extensions: new Dictionary<string, object?>
        {
            ["errorCode"] = AdminErrors.CategoryNotFound.Code,
        });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
