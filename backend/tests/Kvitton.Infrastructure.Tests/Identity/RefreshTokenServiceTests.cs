using System.Security.Cryptography;
using System.Text;
using Kvitton.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Identity;

public class RefreshTokenServiceTests
{
    private static RefreshTokenOptions Resolve(string? persistentDays = "30", string? sessionHours = "12")
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RefreshToken:PersistentDays"] = persistentDays,
                ["RefreshToken:SessionHours"] = sessionHours,
            })
            .Build();

        var provider = new ServiceCollection()
            .AddKvittonRefreshTokens(configuration)
            .BuildServiceProvider();

        return provider.GetRequiredService<IOptions<RefreshTokenOptions>>().Value;
    }

    [Fact]
    public void The_stored_hash_is_sha256_of_the_token_and_exactly_32_bytes()
    {
        const string token = "a-refresh-token-value";

        var hash = RefreshTokenService.Hash(token);

        Assert.Equal(32, hash.Length);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token)), hash);
    }

    [Fact]
    public void The_same_token_always_hashes_the_same_way()
    {
        Assert.Equal(
            RefreshTokenService.Hash("token"),
            RefreshTokenService.Hash("token"));
    }

    [Fact]
    public void Generated_tokens_are_unpredictable_and_url_safe()
    {
        var tokens = Enumerable.Range(0, 200)
            .Select(_ => RefreshTokenService.CreateTokenValue())
            .ToList();

        Assert.Equal(200, tokens.Distinct(StringComparer.Ordinal).Count());

        foreach (var token in tokens)
        {
            Assert.Equal(43, token.Length);
            Assert.DoesNotContain('+', token);
            Assert.DoesNotContain('/', token);
            Assert.DoesNotContain('=', token);
        }
    }

    [Fact]
    public void Remember_me_lasts_thirty_days_and_a_plain_session_twelve_hours()
    {
        var issuedAt = new DateTimeOffset(2026, 7, 29, 12, 0, 0, TimeSpan.Zero);
        var options = Resolve();

        Assert.Equal(
            issuedAt.AddDays(30),
            RefreshTokenService.ExpiryFor(options, isPersistent: true, issuedAt));

        Assert.Equal(
            issuedAt.AddHours(12),
            RefreshTokenService.ExpiryFor(options, isPersistent: false, issuedAt));
    }

    [Fact]
    public void The_defaults_match_the_spec_without_any_configuration()
    {
        var configuration = new ConfigurationBuilder().Build();

        var provider = new ServiceCollection()
            .AddKvittonRefreshTokens(configuration)
            .BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<RefreshTokenOptions>>().Value;

        Assert.Equal(30, options.PersistentDays);
        Assert.Equal(12, options.SessionHours);
    }

    [Fact]
    public void A_lifetime_of_zero_or_less_is_rejected_at_startup()
    {
        Assert.Throws<OptionsValidationException>(() => Resolve(persistentDays: "0"));
        Assert.Throws<OptionsValidationException>(() => Resolve(sessionHours: "-1"));
    }
}
