namespace Kvitton.Application.Identity;

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAtUtc);

public interface IAccessTokenIssuer
{
    public AccessToken Issue(
        Guid userId,
        string email,
        IReadOnlyList<string> roles,
        bool emailVerified,
        Guid sessionKey = default);
}
