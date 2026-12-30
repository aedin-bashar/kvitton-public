using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Returns;

namespace Kvitton.Api.Endpoints;

public sealed record OpenReturnResponse(
    Guid ReceiptId,
    string? MerchantName,
    DateOnly PurchaseDate,
    decimal? TotalAmount,
    string? CurrencyCode,
    DateOnly ReturnDeadline,
    int DaysRemaining);

public static class ReturnsEndpoints
{
    public static IEndpointRouteBuilder MapReturnsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapGet("/api/returns/open", ListOpenAsync)
            .WithName("ListOpenReturns")
            .RequireAuthorization();

        return endpoints;
    }

    internal static async Task<IResult> ListOpenAsync(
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
            .SendAsync(new ListOpenReturns(userId), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            returns => TypedResults.Ok(returns.Select(ToResponse).ToArray()),
            Refuse);
    }

    private static OpenReturnResponse ToResponse(OpenReturnView view) => new(
        view.ReceiptId,
        view.MerchantName,
        view.PurchaseDate,
        view.TotalAmount,
        view.CurrencyCode,
        view.ReturnDeadline,
        view.DaysRemaining);

    private static IResult Refuse(Error error) => Problem(
        StatusCodes.Status400BadRequest,
        "Open returns could not be read",
        "That request could not be understood.",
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
