using Kvitton.Api.Diagnostics;
using Microsoft.AspNetCore.Routing;

namespace Kvitton.Api.Hosting;

public sealed class SpaFallbackConstraint : IRouteConstraint
{
    public const string Name = "notapi";

    public bool Match(
        HttpContext? httpContext,
        IRouter? route,
        string routeKey,
        RouteValueDictionary values,
        RouteDirection routeDirection) =>
        httpContext is null
        || !httpContext.Request.Path.StartsWithSegments(StatusCodeProblems.ApiPrefix);
}
