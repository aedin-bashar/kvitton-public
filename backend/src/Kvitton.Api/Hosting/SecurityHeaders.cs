namespace Kvitton.Api.Hosting;

public sealed class SecurityHeadersMiddleware
{
    internal const string ContentSecurityPolicy =
        "default-src 'self'; " +
        "base-uri 'self'; " +
        "object-src 'none'; " +
        "frame-ancestors 'none'; " +
        "form-action 'self'; " +
        "img-src 'self' data: blob: https://tile.openstreetmap.org; " +
        "script-src 'self'; " +
        "style-src 'self' 'unsafe-inline'; " +
        "font-src 'self'; " +
        // Angular's service worker fetches map images under connect-src.
        "connect-src 'self' https://tile.openstreetmap.org; " +
        "worker-src 'self' blob:; " +
        "manifest-src 'self'";

    internal const string ReferrerPolicy = "no-referrer";

    internal const string PermissionsPolicy =
        "accelerometer=(), autoplay=(), camera=(self), display-capture=(), " +
        "encrypted-media=(), fullscreen=(self), geolocation=(self), gyroscope=(), " +
        "magnetometer=(), microphone=(), payment=(), usb=()";

    internal const string StrictTransportSecurity = "max-age=31536000; includeSubDomains";

    private const string ContentSecurityPolicyHeader = "Content-Security-Policy";
    private const string ContentTypeOptionsHeader = "X-Content-Type-Options";
    private const string ReferrerPolicyHeader = "Referrer-Policy";
    private const string PermissionsPolicyHeader = "Permissions-Policy";
    private const string FrameOptionsHeader = "X-Frame-Options";
    private const string StrictTransportSecurityHeader = "Strict-Transport-Security";

    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next) => _next = next;

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Response.OnStarting(
            static state =>
            {
                var httpContext = (HttpContext)state;
                var headers = httpContext.Response.Headers;

                if (!headers.ContainsKey(ContentSecurityPolicyHeader))
                {
                    headers[ContentSecurityPolicyHeader] = ContentSecurityPolicy;
                }

                headers[ContentTypeOptionsHeader] = "nosniff";
                headers[ReferrerPolicyHeader] = ReferrerPolicy;
                headers[PermissionsPolicyHeader] = PermissionsPolicy;

                headers[FrameOptionsHeader] = "DENY";

                if (httpContext.Request.IsHttps)
                {
                    headers[StrictTransportSecurityHeader] = StrictTransportSecurity;
                }

                return Task.CompletedTask;
            },
            context);

        return _next(context);
    }
}

public static class SecurityHeadersApplicationBuilderExtensions
{
    public static IApplicationBuilder UseKvittonSecurityHeaders(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return app.UseMiddleware<SecurityHeadersMiddleware>();
    }
}
