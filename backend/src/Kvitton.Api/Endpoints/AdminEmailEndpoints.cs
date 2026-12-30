using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Endpoints;

public sealed record AdminTestEmailResponse(bool Sent, string? FailureReason);

public static class AdminEmailEndpoints
{
    public static IEndpointRouteBuilder MapAdminEmailEndpoints(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapPost("/email/test", PostTestAsync).WithName("SendAdminTestEmail");

        return admin;
    }

    internal static async Task<IResult> PostTestAsync(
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
            new SendAdminTestEmail(adminId, adminEmail, DescribeCaller(httpContext)),
            cancellationToken).ConfigureAwait(false);

        return result.Match(outcome => TypedResults.Ok(ToResponse(outcome)), Refuse);
    }

    private static string DescribeCaller(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static AdminTestEmailResponse ToResponse(AdminTestEmailOutcome outcome) =>
        new(outcome.Sent, outcome.FailureReason);

    private static IResult Refuse(Error error) => TypedResults.Problem(
        title: "Test email could not be sent",
        detail: "Kvitton could not answer that request.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
