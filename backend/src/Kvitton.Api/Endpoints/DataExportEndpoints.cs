using Kvitton.Api.RateLimiting;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Privacy;

namespace Kvitton.Api.Endpoints;

public static class DataExportEndpoints
{
    private const string Route = "/api/me/data-export";

    private const string ZipContentType = "application/zip";

    public static IEndpointRouteBuilder MapDataExportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapGet(Route, ExportAsync)
            .WithName("ExportMyData")
            .RequireAuthorization()
            .RequireRateLimiting(KvittonRateLimitPolicies.Export);

        return endpoints;
    }

    internal static async Task<IResult> ExportAsync(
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
            .SendAsync(new ExportMyData(userId), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(Download, Refuse);
    }

    private static IResult Download(MyDataArchive archive) =>
        TypedResults.File(archive.Bytes, ZipContentType, archive.FileName);

    private static IResult Refuse(Error error) => error.Code switch
    {
        "auth.invalid_credentials" => Unidentified(),
        _ => Problem(
            StatusCodes.Status400BadRequest,
            "Export could not be produced",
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
