using Kvitton.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Identity;

public class JwtOptionsValidationTests
{
    private const string ValidKey = "a-development-signing-key-of-sufficient-length";

    private static JwtOptions Resolve(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var provider = new ServiceCollection()
            .AddKvittonJwt(configuration)
            .BuildServiceProvider();

        return provider.GetRequiredService<IOptions<JwtOptions>>().Value;
    }

    private static Dictionary<string, string?> Settings(
        string? issuer = "https://kvitton.test",
        string? audience = "kvitton",
        string? signingKey = ValidKey,
        string? accessTokenMinutes = "15") =>
        new()
        {
            ["Jwt:Issuer"] = issuer,
            ["Jwt:Audience"] = audience,
            ["Jwt:SigningKey"] = signingKey,
            ["Jwt:AccessTokenMinutes"] = accessTokenMinutes,
        };

    [Fact]
    public void A_complete_configuration_binds()
    {
        var options = Resolve(Settings());

        Assert.Equal("https://kvitton.test", options.Issuer);
        Assert.Equal("kvitton", options.Audience);
        Assert.Equal(15, options.AccessTokenMinutes);
    }

    [Fact]
    public void A_missing_signing_key_is_rejected()
    {
        var exception = Assert.Throws<OptionsValidationException>(
            () => Resolve(Settings(signingKey: "")));

        Assert.Contains(nameof(JwtOptions.SigningKey), string.Join(" ", exception.Failures), StringComparison.Ordinal);
    }

    [Fact]
    public void A_signing_key_too_short_for_hmac_sha256_is_rejected()
    {
        var tooShort = new string('k', JwtOptions.MinimumSigningKeyLength - 1);

        Assert.Throws<OptionsValidationException>(() => Resolve(Settings(signingKey: tooShort)));
    }

    [Fact]
    public void A_missing_issuer_or_audience_is_rejected()
    {
        Assert.Throws<OptionsValidationException>(() => Resolve(Settings(issuer: "")));
        Assert.Throws<OptionsValidationException>(() => Resolve(Settings(audience: "")));
    }

    [Fact]
    public void An_access_token_lifetime_beyond_an_hour_is_rejected()
    {
        Assert.Throws<OptionsValidationException>(() => Resolve(Settings(accessTokenMinutes: "1440")));
        Assert.Throws<OptionsValidationException>(() => Resolve(Settings(accessTokenMinutes: "0")));
    }
}
