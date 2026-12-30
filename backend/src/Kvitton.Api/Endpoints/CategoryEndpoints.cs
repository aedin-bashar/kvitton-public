using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Domain.Categories;

namespace Kvitton.Api.Endpoints;

public sealed record CategoryResponse(
    Guid Id,
    string Key,
    string NameSv,
    string NameEn,
    string IconName,
    string ColorHex,
    bool IsSystem,
    bool IsActive);

public sealed record CreateCategoryRequest(
    string? NameSv,
    string? NameEn,
    string? IconName,
    string? ColorHex);

public sealed record UpdateCategoryRequest(
    string? NameSv,
    string? NameEn,
    string? IconName,
    string? ColorHex,
    bool? IsActive);

public static class CategoryEndpoints
{
    public static IEndpointRouteBuilder MapCategoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapGet("/api/categories", ListAsync)
            .WithName("ListCategories")
            .RequireAuthorization();

        endpoints
            .MapPost("/api/categories", CreateAsync)
            .WithName("CreateCategory")
            .RequireAuthorization();

        endpoints
            .MapPut("/api/categories/{id:guid}", UpdateAsync)
            .WithName("UpdateCategory")
            .RequireAuthorization();

        return endpoints;
    }

    internal static async Task<IResult> ListAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? includeRetired = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseFlag(includeRetired, out var wantRetired))
        {
            return MalformedFlag();
        }

        var result = await dispatcher
            .SendAsync(new ListCategories(userId, wantRetired), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            categories => TypedResults.Ok(
                categories.Select(ToResponse).ToArray()),
            Refuse);
    }

    internal static async Task<IResult> CreateAsync(
        CreateCategoryRequest? request,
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

        var command = new CreateCategory(
            userId,
            request?.NameSv ?? string.Empty,
            request?.NameEn ?? string.Empty,
            request?.IconName ?? string.Empty,
            request?.ColorHex ?? string.Empty);

        var result = await dispatcher.SendAsync(command, cancellationToken).ConfigureAwait(false);

        return result.Match(
            summary => TypedResults.Created($"/api/categories/{summary.Id}", ToResponse(summary)),
            Refuse);
    }

    internal static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateCategoryRequest? request,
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

        if (id == Guid.Empty)
        {
            return NotFoundCategory();
        }

        var command = new UpdateCategory(
            userId,
            new CategoryId(id),
            request?.NameSv ?? string.Empty,
            request?.NameEn ?? string.Empty,
            request?.IconName ?? string.Empty,
            request?.ColorHex ?? string.Empty,
            request?.IsActive ?? true);

        var result = await dispatcher.SendAsync(command, cancellationToken).ConfigureAwait(false);

        return result.Match(
            summary => TypedResults.Ok(ToResponse(summary)),
            Refuse);
    }

    private static bool TryParseFlag(string? value, out bool flag)
    {
        flag = false;

        return string.IsNullOrEmpty(value)
            || bool.TryParse(value, out flag);
    }

    private static CategoryResponse ToResponse(CategorySummary category) => new(
        category.Id,
        category.Key,
        category.NameSv,
        category.NameEn,
        category.IconName,
        category.ColorHex,
        category.IsSystem,
        category.IsActive);

    private static IResult Refuse(Error error) => error.Code switch
    {
        "category.not_found" => NotFoundCategory(),
        _ => Problem(
            StatusCodes.Status400BadRequest,
            "Category could not be saved",
            "Send a name in both languages, an icon, and a colour as '#rrggbb'.",
            error.Code),
    };

    private static IResult NotFoundCategory() => Problem(
        StatusCodes.Status404NotFound,
        "No such category",
        "Kvitton has no category with that id that this account can change.",
        CategoryErrors.NotFound.Code);

    private static IResult MalformedFlag() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a flag",
        "includeRetired must be 'true' or 'false' when it is present.",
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
