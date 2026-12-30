using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Domain.Categories;

namespace Kvitton.Api.Endpoints;

public sealed record CategoryRuleResponse(
    Guid Id,
    string? Merchant,
    string MerchantKey,
    Guid CategoryId,
    string CategoryNameSv,
    string CategoryNameEn,
    string CategoryColorHex,
    string CategoryIconName,
    int TimesApplied,
    DateTimeOffset CreatedAtUtc);

public static class CategoryRuleEndpoints
{
    public static IEndpointRouteBuilder MapCategoryRuleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapGet("/api/category-rules", ListAsync)
            .WithName("ListCategoryRules")
            .RequireAuthorization();

        endpoints
            .MapDelete("/api/category-rules/{id:guid}", DeleteAsync)
            .WithName("DeleteCategoryRule")
            .RequireAuthorization();

        return endpoints;
    }

    internal static async Task<IResult> ListAsync(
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
            .SendAsync(new ListCategoryRules(userId), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            rules => TypedResults.Ok(
                rules
                    .Select(rule => new CategoryRuleResponse(
                        rule.RuleId,
                        rule.MerchantName,
                        rule.MerchantKey,
                        rule.CategoryId,
                        rule.CategoryNameSv,
                        rule.CategoryNameEn,
                        rule.CategoryColorHex,
                        rule.CategoryIconName,
                        rule.TimesApplied,
                        rule.CreatedAtUtc))
                    .ToArray()),
            Refuse);
    }

    internal static async Task<IResult> DeleteAsync(
        Guid id,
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
            return TypedResults.NoContent();
        }

        var result = await dispatcher
            .SendAsync(new DeleteCategoryRule(userId, new CategoryRuleId(id)), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    private static IResult Refuse(Error error) => Problem(
        StatusCodes.Status400BadRequest,
        "Category rules could not be read",
        "Kvitton could not answer that request.",
        error.Code);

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
