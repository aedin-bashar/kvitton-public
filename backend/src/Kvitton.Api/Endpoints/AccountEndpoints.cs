using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Privacy;

namespace Kvitton.Api.Endpoints;

public static class AccountEndpoints
{
    private const string Route = "/api/me";

    private const string LoggerCategory = "Kvitton.Api.Endpoints.AccountEndpoints";

    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapDelete(Route, EraseAsync)
            .WithName("EraseMyAccount")
            .RequireAuthorization();

        return endpoints;
    }

    internal static async Task<IResult> EraseAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        var result = await dispatcher
            .SendAsync(new EraseMyAccount(userId), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            report => Erased(userId, report, loggerFactory),
            Refuse);
    }

    private static IResult Erased(Guid userId, AccountErasureReport report, ILoggerFactory loggerFactory)
    {
        loggerFactory
            .CreateLogger(LoggerCategory)
            .LogInformation(
                "Erased the account for {Email} ({UserId}) at the user's request (GDPR, spec §20). "
                + "{ReceiptsErased} receipt(s) and {ImagesErased} image(s) removed.",
                report.Email,
                userId,
                report.ReceiptsErased,
                report.ImagesErased);

        return TypedResults.NoContent();
    }

    private static IResult Refuse(Error error) => error.Code switch
    {
        "auth.invalid_credentials" => Unidentified(),
        _ => Problem(
            StatusCodes.Status400BadRequest,
            "Account could not be erased",
            "That request could not be understood.",
            error.Code),
    };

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
