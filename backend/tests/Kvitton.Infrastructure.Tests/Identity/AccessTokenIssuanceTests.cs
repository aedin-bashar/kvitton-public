using System.Security.Claims;
using Kvitton.Application.Identity;
using Kvitton.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Kvitton.Infrastructure.Tests.Identity;

public class AccessTokenIssuanceTests
{
    private const string SigningKey = "a-development-signing-key-of-sufficient-length"; // gitleaks:allow
    private const string Issuer = "https://kvitton.test";
    private const string Audience = "kvitton";

    private static readonly Guid UserId = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private sealed record Harness(IAccessTokenIssuer Issuer, TokenValidationParameters Validation);

    private static Harness Build(TimeProvider? timeProvider = null, int accessTokenMinutes = 15)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = Issuer,
                ["Jwt:Audience"] = Audience,
                ["Jwt:SigningKey"] = SigningKey,
                ["Jwt:AccessTokenMinutes"] = accessTokenMinutes.ToString(),
            })
            .Build();

        var services = new ServiceCollection();

        if (timeProvider is not null)
        {
            services.AddSingleton(timeProvider);
        }

        services.AddLogging();
        services.AddKvittonJwt(configuration);

        var provider = services.BuildServiceProvider();

        var bearer = provider
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        return new Harness(
            provider.GetRequiredService<IAccessTokenIssuer>(),
            bearer.TokenValidationParameters);
    }

    private static async Task<TokenValidationResult> ValidateAsync(Harness harness, string token) =>
        await new JsonWebTokenHandler().ValidateTokenAsync(token, harness.Validation);

    [Fact]
    public async Task An_issued_token_is_accepted_by_the_applications_own_validation()
    {
        var harness = Build();

        var token = harness.Issuer.Issue(
            UserId,
            "someone@example.com",
            [KvittonRoles.User],
            emailVerified: true);

        var result = await ValidateAsync(harness, token.Value);

        Assert.True(result.IsValid, result.Exception?.Message);
    }

    [Fact]
    public async Task The_token_carries_the_id_email_and_roles()
    {
        var harness = Build();

        var token = harness.Issuer.Issue(
            UserId,
            "someone@example.com",
            [KvittonRoles.User, KvittonRoles.Admin],
            emailVerified: true);

        var result = await ValidateAsync(harness, token.Value);

        Assert.True(result.IsValid, result.Exception?.Message);
        Assert.Equal(UserId.ToString(), result.Claims["sub"]);
        Assert.Equal("someone@example.com", result.Claims["email"]);
    }

    [Fact]
    public async Task A_validated_token_drives_CurrentUser()
    {
        var harness = Build();

        var token = harness.Issuer.Issue(
            UserId,
            "admin@example.com",
            [KvittonRoles.Admin],
            emailVerified: true);

        var result = await ValidateAsync(harness, token.Value);

        Assert.True(result.IsValid, result.Exception?.Message);

        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(result.ClaimsIdentity) },
        };

        var currentUser = new CurrentUser(accessor);

        Assert.Equal(UserId, currentUser.UserId);
        Assert.Equal("admin@example.com", currentUser.Email);
        Assert.True(currentUser.IsAdmin);
        Assert.True(currentUser.EmailVerified);
    }

    [Fact]
    public async Task An_unverified_users_token_says_so_all_the_way_through()
    {
        var harness = Build();

        var token = harness.Issuer.Issue(
            UserId,
            "unverified@example.com",
            [KvittonRoles.User],
            emailVerified: false);

        var result = await ValidateAsync(harness, token.Value);

        Assert.True(result.IsValid, result.Exception?.Message);

        Assert.Equal("false", result.Claims["email_verified"]);

        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(result.ClaimsIdentity) },
        };

        Assert.False(new CurrentUser(accessor).EmailVerified);
    }

    [Fact]
    public async Task A_user_without_the_admin_role_is_not_an_admin()
    {
        var harness = Build();

        var token = harness.Issuer.Issue(
            UserId,
            "someone@example.com",
            [KvittonRoles.User],
            emailVerified: true);

        var result = await ValidateAsync(harness, token.Value);

        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(result.ClaimsIdentity) },
        };

        Assert.False(new CurrentUser(accessor).IsAdmin);
    }

    [Fact]
    public void The_token_expires_after_the_configured_lifetime()
    {
        var issuedAt = new DateTimeOffset(2026, 7, 29, 12, 0, 0, TimeSpan.Zero);
        var harness = Build(new FixedTimeProvider(issuedAt));

        var token = harness.Issuer.Issue(UserId, "someone@example.com", [], emailVerified: true);

        Assert.Equal(issuedAt.AddMinutes(15), token.ExpiresAtUtc);
    }

    [Fact]
    public async Task A_token_that_expired_two_minutes_ago_is_rejected()
    {
        var harness = Build();

        var expired = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity([new Claim("sub", UserId.ToString())]),
            Expires = DateTime.UtcNow.AddMinutes(-2),
            SigningCredentials = new SigningCredentials(
                JwtAccessTokenIssuer.CreateSecurityKey(SigningKey),
                SecurityAlgorithms.HmacSha256),
        });

        Assert.False((await ValidateAsync(harness, expired)).IsValid);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_rejected()
    {
        var harness = Build();

        var forged = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity([new Claim("sub", UserId.ToString())]),
            Expires = DateTime.UtcNow.AddMinutes(15),
            SigningCredentials = new SigningCredentials(
                JwtAccessTokenIssuer.CreateSecurityKey("a-completely-different-key-of-good-length"),
                SecurityAlgorithms.HmacSha256),
        });

        Assert.False((await ValidateAsync(harness, forged)).IsValid);
    }

    [Fact]
    public async Task A_token_from_another_issuer_is_rejected()
    {
        var harness = Build();

        var wrongIssuer = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "https://somewhere-else.test",
            Audience = Audience,
            Subject = new ClaimsIdentity([new Claim("sub", UserId.ToString())]),
            Expires = DateTime.UtcNow.AddMinutes(15),
            SigningCredentials = new SigningCredentials(
                JwtAccessTokenIssuer.CreateSecurityKey(SigningKey),
                SecurityAlgorithms.HmacSha256),
        });

        Assert.False((await ValidateAsync(harness, wrongIssuer)).IsValid);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now = _now.Add(by);
    }
}
