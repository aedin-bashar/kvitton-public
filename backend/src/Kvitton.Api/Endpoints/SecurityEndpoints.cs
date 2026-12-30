using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Kvitton.Api.Endpoints;

internal static class SecurityEndpoints
{
    internal static void MapSecurityEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/security", ReadAsync).RequireAuthorization();
        group.MapPost("/logout-others", LogoutOthersAsync).RequireAuthorization();
    }

    private static async Task<IResult> ReadAsync(ICurrentUser current, [FromServices] IAccountSecurity security,
        HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (current.UserId is not { } id)
        {
            return TypedResults.Unauthorized();
        }

        var overview = await security.ReadAsync(id, cancellationToken).ConfigureAwait(false);
        return overview is null ? TypedResults.Unauthorized() : TypedResults.Ok(overview);
    }

    private static async Task<IResult> LogoutOthersAsync(ICurrentUser current, IRefreshTokenService sessions,
        HttpContext context, CancellationToken cancellationToken)
    {
        if (current.UserId is not { } id)
        {
            return TypedResults.Unauthorized();
        }

        var cookie = context.Request.Cookies[RefreshTokenCookie.Name];
        var live = await sessions.GetSessionsAsync(id, cookie, cancellationToken).ConfigureAwait(false);
        if (!live.Any(session => session.IsCurrent))
        {
            return TypedResults.Conflict();
        }

        await sessions.RevokeOtherSessionsAsync(id, cookie, cancellationToken).ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
