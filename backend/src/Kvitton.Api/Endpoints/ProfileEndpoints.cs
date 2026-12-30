using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Profile;

namespace Kvitton.Api.Endpoints;

public sealed record ProfileResponse(
    string? DisplayName,
    bool EmailVerified,
    string LanguageCode,
    string CurrencyCode,
    string? HomeCity);

public sealed record UpdateProfileRequest(
    string? DisplayName,
    string? LanguageCode,
    string? CurrencyCode,
    string? HomeCity);

public static class ProfileEndpoints
{
    private const string Route = "/api/me/profile";

    public static IEndpointRouteBuilder MapProfileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapGet(Route, GetAsync)
            .WithName("GetProfile")
            .RequireAuthorization();

        endpoints
            .MapPut(Route, UpdateAsync)
            .WithName("UpdateProfile")
            .RequireAuthorization();

        return endpoints;
    }

    internal static async Task<IResult> GetAsync(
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
            .SendAsync(new GetProfile(userId), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(profile => TypedResults.Ok(ToResponse(profile)), Refuse);
    }

    internal static async Task<IResult> UpdateAsync(
        UpdateProfileRequest? request,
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

        var command = new UpdateProfile(
            userId,
            request?.DisplayName,
            request?.LanguageCode ?? string.Empty,
            request?.CurrencyCode ?? string.Empty,
            request?.HomeCity);

        var result = await dispatcher.SendAsync(command, cancellationToken).ConfigureAwait(false);

        return result.Match(profile => TypedResults.Ok(ToResponse(profile)), Refuse);
    }

    private static ProfileResponse ToResponse(ProfileView profile) => new(
        profile.DisplayName,
        profile.EmailVerified,
        profile.LanguageCode,
        profile.CurrencyCode,
        profile.HomeCity);

    private static IResult Refuse(Error error) => error.Code switch
    {
        "auth.invalid_credentials" => Unidentified(),
        _ => Problem(
            StatusCodes.Status400BadRequest,
            "Profile could not be saved",
            "Send a supported language ('sv' or 'en'), a three-letter currency code, and a name "
            + "and home city each at most 120 characters.",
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
