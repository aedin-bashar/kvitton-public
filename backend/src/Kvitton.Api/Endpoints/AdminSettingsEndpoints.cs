using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Endpoints;

public sealed record AdminSettingsResponse(
    bool SignupOpen,
    int DefaultUserMonthlyPages,
    string MaintenanceBannerText);

public sealed record UpdateAdminSettingsRequest(
    bool? SignupOpen,
    int? DefaultUserMonthlyPages,
    string? MaintenanceBannerText);

public static class AdminSettingsEndpoints
{
    public static IEndpointRouteBuilder MapAdminSettingsEndpoints(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/settings", GetAsync).WithName("GetAdminSettings");
        admin.MapPut("/settings", UpdateAsync).WithName("UpdateAdminSettings");

        return admin;
    }

    internal static async Task<IResult> GetAsync(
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
            .SendAsync(new GetAdminSettings(), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(settings => TypedResults.Ok(ToResponse(settings)), Refuse);
    }

    internal static async Task<IResult> UpdateAsync(
        UpdateAdminSettingsRequest? request,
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

        var result = await dispatcher.SendAsync(
            new UpdateAdminSettings(
                adminId,
                adminEmail,
                DescribeCaller(httpContext),
                request?.SignupOpen,
                request?.DefaultUserMonthlyPages,
                request?.MaintenanceBannerText),
            cancellationToken).ConfigureAwait(false);

        return result.Match(settings => TypedResults.Ok(ToResponse(settings)), Refuse);
    }

    private static string DescribeCaller(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static AdminSettingsResponse ToResponse(AdminSettings settings) => new(
        settings.SignupOpen,
        settings.DefaultUserMonthlyPages,
        settings.MaintenanceBannerText);

    private static IResult Refuse(Error error) => TypedResults.Problem(
        title: "Settings could not be saved",
        detail: "Kvitton could not answer that request.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
