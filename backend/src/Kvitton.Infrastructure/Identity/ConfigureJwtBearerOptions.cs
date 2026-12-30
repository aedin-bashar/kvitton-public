using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Kvitton.Infrastructure.Identity;

public sealed class ConfigureJwtBearerOptions : IConfigureNamedOptions<JwtBearerOptions>
{
    private readonly IOptionsMonitor<JwtOptions> _jwtOptions;

    public ConfigureJwtBearerOptions(IOptionsMonitor<JwtOptions> jwtOptions)
    {
        ArgumentNullException.ThrowIfNull(jwtOptions);

        _jwtOptions = jwtOptions;
    }

    public void Configure(string? name, JwtBearerOptions options)
    {
        if (name != JwtBearerDefaults.AuthenticationScheme)
        {
            return;
        }

        Configure(options);
    }

    public void Configure(JwtBearerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var jwt = _jwtOptions.CurrentValue;

        options.MapInboundClaims = false;
        options.Events.OnTokenValidated = async context =>
        {
            if (!Guid.TryParse(context.Principal?.FindFirst(JwtClaimNames.Subject)?.Value, out var owner)
                || !Guid.TryParse(context.Principal?.FindFirst("sid")?.Value, out var key)
                || key == Guid.Empty
                || !await context.HttpContext.RequestServices.GetRequiredService<IRefreshTokenService>()
                    .IsActiveAsync(owner, key, context.HttpContext.RequestAborted).ConfigureAwait(false))
            {
                context.Fail("Session ended.");
            }
        };

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,

            ValidateAudience = true,
            ValidAudience = jwt.Audience,

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = JwtAccessTokenIssuer.CreateSecurityKey(jwt.SigningKey),

            ValidateLifetime = true,

            ClockSkew = TimeSpan.FromSeconds(30),

            NameClaimType = JwtClaimNames.Email,
            RoleClaimType = JwtClaimNames.Role,
        };
    }
}
