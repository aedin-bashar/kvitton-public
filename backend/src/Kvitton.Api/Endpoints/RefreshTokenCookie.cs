using Kvitton.Application.Identity;

namespace Kvitton.Api.Endpoints;

internal static class RefreshTokenCookie
{
    internal const string Name = "kvitton_refresh_token";

    internal const string Path = "/api/auth";

    internal static void Append(HttpResponse response, IssuedRefreshToken token)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(token);

        response.Cookies.Append(
            Name,
            token.Value,
            Options(token.IsPersistent ? token.ExpiresAtUtc : null));
    }

    internal static void Delete(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        response.Cookies.Delete(Name, Options(null));
    }

    private static CookieOptions Options(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,

        Secure = true,

        SameSite = SameSiteMode.Strict,

        Path = Path,

        Expires = expires,
    };
}
