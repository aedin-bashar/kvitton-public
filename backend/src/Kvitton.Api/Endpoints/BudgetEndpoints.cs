using Kvitton.Application.Budgets;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;

namespace Kvitton.Api.Endpoints;

public sealed record BudgetResponse(
    Guid Id,
    Guid? CategoryId,
    string PeriodType,
    decimal AmountLimit,
    string CurrencyCode,
    DateOnly StartDate,
    bool IsActive,
    BudgetProgressResponse Progress);

public sealed record BudgetProgressResponse(
    DateOnly PeriodStart,
    DateOnly PeriodEndExclusive,
    decimal Limit,
    decimal Spent,
    decimal Remaining,
    decimal FractionUsed,
    int DaysElapsed,
    int DaysRemaining,
    decimal Projected,
    decimal ProjectedOverspend,
    bool IsOverBudget,
    bool IsProjectedToExceed);

public sealed record CreateBudgetRequest(
    Guid? CategoryId,
    string? PeriodType,
    decimal? AmountLimit,
    string? CurrencyCode,
    DateOnly? StartDate);

public sealed record UpdateBudgetRequest(
    Guid? CategoryId,
    string? PeriodType,
    decimal? AmountLimit);

public static class BudgetEndpoints
{
    public static IEndpointRouteBuilder MapBudgetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapGet("/api/budgets", ListAsync)
            .WithName("ListBudgets")
            .RequireAuthorization();

        endpoints
            .MapPost("/api/budgets", CreateAsync)
            .WithName("CreateBudget")
            .RequireAuthorization();

        endpoints
            .MapPut("/api/budgets/{id:guid}", UpdateAsync)
            .WithName("UpdateBudget")
            .RequireAuthorization();

        endpoints
            .MapDelete("/api/budgets/{id:guid}", DeleteAsync)
            .WithName("DeleteBudget")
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
            .SendAsync(new ListBudgets(userId), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            budgets => TypedResults.Ok(budgets.Select(ToResponse).ToArray()),
            Refuse);
    }

    internal static async Task<IResult> CreateAsync(
        CreateBudgetRequest? request,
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

        if (!TryReadCategory(request?.CategoryId, out var categoryId)
            || !TryParsePeriodType(request?.PeriodType, out var periodType))
        {
            return Malformed();
        }

        var command = new CreateBudget(
            userId,
            categoryId,
            periodType,
            request?.AmountLimit ?? decimal.Zero,
            request?.CurrencyCode ?? string.Empty,
            request?.StartDate ?? default);

        var result = await dispatcher.SendAsync(command, cancellationToken).ConfigureAwait(false);

        return result.Match(
            view => TypedResults.Created($"/api/budgets/{view.Id}", ToResponse(view)),
            Refuse);
    }

    internal static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateBudgetRequest? request,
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
            return NotFoundBudget();
        }

        if (!TryReadCategory(request?.CategoryId, out var categoryId)
            || !TryParsePeriodType(request?.PeriodType, out var periodType))
        {
            return Malformed();
        }

        var command = new UpdateBudget(
            userId,
            new BudgetId(id),
            categoryId,
            periodType,
            request?.AmountLimit ?? decimal.Zero);

        var result = await dispatcher.SendAsync(command, cancellationToken).ConfigureAwait(false);

        return result.Match(view => TypedResults.Ok(ToResponse(view)), Refuse);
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
            .SendAsync(new DeleteBudget(userId, new BudgetId(id)), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    private static bool TryReadCategory(Guid? value, out CategoryId? categoryId)
    {
        categoryId = null;

        if (value is not { } guid)
        {
            return true;
        }

        if (guid == Guid.Empty)
        {
            return false;
        }

        categoryId = new CategoryId(guid);

        return true;
    }

    private static bool TryParsePeriodType(string? value, out BudgetPeriodType periodType)
    {
        periodType = default;

        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        foreach (var candidate in Enum.GetValues<BudgetPeriodType>())
        {
            if (string.Equals(value, candidate.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                periodType = candidate;

                return true;
            }
        }

        return false;
    }

    private static BudgetResponse ToResponse(BudgetView budget) => new(
        budget.Id,
        budget.CategoryId,
        budget.PeriodType.ToString().ToLowerInvariant(),
        budget.AmountLimit,
        budget.CurrencyCode,
        budget.StartDate,
        budget.IsActive,
        new BudgetProgressResponse(
            budget.PeriodStart,
            budget.PeriodEndExclusive,
            budget.AmountLimit,
            budget.Spent,
            budget.Remaining,
            budget.FractionUsed,
            budget.DaysElapsed,
            budget.DaysRemaining,
            budget.Projected,
            budget.ProjectedOverspend,
            budget.IsOverBudget,
            budget.IsProjectedToExceed));

    private static IResult Refuse(Error error) => error.Code switch
    {
        "budget.not_found" => NotFoundBudget(),
        _ => Problem(
            StatusCodes.Status400BadRequest,
            "Budget could not be saved",
            "Send a positive limit, a currency, a start date, and a period of 'monthly' or 'weekly'.",
            error.Code),
    };

    private static IResult NotFoundBudget() => Problem(
        StatusCodes.Status404NotFound,
        "No such budget",
        "Kvitton has no budget with that id that this account can change.",
        BudgetErrors.NotFound.Code);

    private static IResult Malformed() => Problem(
        StatusCodes.Status400BadRequest,
        "Budget could not be saved",
        "Send a positive limit, a currency, a start date, and a period of 'monthly' or 'weekly'.",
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
