using System.Security.Claims;
using System.Text;
using Kvitton.Application.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Kvitton.Infrastructure.Identity;

public sealed class JwtAccessTokenIssuer : IAccessTokenIssuer
{
    private readonly IOptionsMonitor<JwtOptions> _options;
    private readonly TimeProvider _timeProvider;

    public JwtAccessTokenIssuer(IOptionsMonitor<JwtOptions> options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _options = options;
        _timeProvider = timeProvider;
    }

    internal static SymmetricSecurityKey CreateSecurityKey(string signingKey) =>
        new(Encoding.UTF8.GetBytes(signingKey));

    public AccessToken Issue(
        Guid userId,
        string email,
        IReadOnlyList<string> roles,
        bool emailVerified,
        Guid sessionKey = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(roles);

        var options = _options.CurrentValue;

        var issuedAt = _timeProvider.GetUtcNow();
        var expiresAt = issuedAt.AddMinutes(options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new("sid", sessionKey.ToString()),
            new(JwtClaimNames.Subject, userId.ToString()),
            new(JwtClaimNames.Email, email),

            new(JwtClaimNames.EmailVerified, emailVerified ? "true" : "false"),

            new(JwtClaimNames.TokenId, Guid.NewGuid().ToString()),
        };

        claims.AddRange(roles.Select(role => new Claim(JwtClaimNames.Role, role)));

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                CreateSecurityKey(options.SigningKey),
                SecurityAlgorithms.HmacSha256),
        };

        var token = new JsonWebTokenHandler().CreateToken(descriptor);

        return new AccessToken(token, expiresAt);
    }
}
