using System.Security.Claims;
using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Http;

namespace Kvitton.Infrastructure.Identity;

public sealed class CurrentUser : ICurrentUser
{
    private const string SubjectClaim = "sub";
    private const string EmailClaim = "email";

    private const string EmailVerifiedClaim = "email_verified";

    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        ArgumentNullException.ThrowIfNull(httpContextAccessor);

        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? UserId =>
        Guid.TryParse(FindClaim(ClaimTypes.NameIdentifier, SubjectClaim), out var userId)
            ? userId
            : null;

    public string? Email => FindClaim(ClaimTypes.Email, EmailClaim);

    public bool IsAdmin => Principal?.IsInRole(KvittonRoles.Admin) ?? false;

    public bool EmailVerified =>
        string.Equals(
            Principal?.FindFirstValue(EmailVerifiedClaim),
            "true",
            StringComparison.OrdinalIgnoreCase);

    private ClaimsPrincipal? Principal
    {
        get
        {
            var principal = _httpContextAccessor.HttpContext?.User;

            return principal?.Identity?.IsAuthenticated == true ? principal : null;
        }
    }

    private string? FindClaim(string preferredType, string fallbackType) =>
        Principal is { } principal
            ? principal.FindFirstValue(preferredType) ?? principal.FindFirstValue(fallbackType)
            : null;
}
