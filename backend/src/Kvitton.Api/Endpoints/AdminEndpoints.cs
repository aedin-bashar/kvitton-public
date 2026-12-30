using Kvitton.Application.Identity;

namespace Kvitton.Api.Endpoints;

public static class AdminEndpoints
{
    public static RouteGroupBuilder MapAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        return endpoints
            .MapGroup("/api/admin")
            .RequireAuthorization(policy => policy.RequireRole(KvittonRoles.Admin));
    }
}
