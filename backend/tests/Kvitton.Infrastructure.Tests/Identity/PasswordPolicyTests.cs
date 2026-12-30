using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Identity;

public class PasswordPolicyTests
{
    private static PasswordOptions PasswordPolicy() => IdentitySettings().Password;

    private static IdentityOptions IdentitySettings()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Kvitton"] = "Server=.;Database=Kvitton;Trusted_Connection=True;",
            })
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDataProtection();
        services.AddKvittonPersistence(configuration);
        services.AddKvittonIdentity(configuration);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<IdentityOptions>>().Value;
    }

    [Fact]
    public void A_password_must_be_at_least_ten_characters()
    {
        Assert.Equal(10, PasswordPolicy().RequiredLength);
    }

    [Fact]
    public void A_password_must_mix_upper_lower_and_digits()
    {
        var policy = PasswordPolicy();

        Assert.True(policy.RequireUppercase);
        Assert.True(policy.RequireLowercase);
        Assert.True(policy.RequireDigit);
    }

    [Fact]
    public void A_password_does_not_have_to_contain_a_symbol()
    {
        Assert.False(PasswordPolicy().RequireNonAlphanumeric);
    }

    [Fact]
    public void An_email_address_may_only_be_registered_once()
    {
        Assert.True(IdentitySettings().User.RequireUniqueEmail);
    }

    [Fact]
    public void Signing_in_does_not_require_a_confirmed_email_address()
    {
        Assert.False(IdentitySettings().SignIn.RequireConfirmedEmail);
    }

    [Fact]
    public void A_verification_link_lasts_the_twenty_four_hours_the_spec_promises()
    {
        Assert.Equal(TimeSpan.FromHours(24), ResolveOptions<DataProtectionTokenProviderOptions>().TokenLifespan);
    }

    [Fact]
    public void A_reset_link_lasts_the_one_hour_the_spec_promises()
    {
        Assert.Equal(TimeSpan.FromHours(1), ResolveOptions<PasswordResetTokenProviderOptions>().TokenLifespan);
    }

    [Fact]
    public void The_two_lifetimes_are_genuinely_separate_instances()
    {
        Assert.NotEqual(
            ResolveOptions<DataProtectionTokenProviderOptions>().TokenLifespan,
            ResolveOptions<PasswordResetTokenProviderOptions>().TokenLifespan);
    }

    [Fact]
    public void Reset_tokens_are_routed_to_Kvittons_provider_and_not_the_stock_one()
    {
        Assert.Equal(
            KvittonTokenProviders.PasswordReset,
            IdentitySettings().Tokens.PasswordResetTokenProvider);
    }

    [Fact]
    public void Verification_tokens_still_use_the_stock_provider()
    {
        Assert.Equal(
            TokenOptions.DefaultProvider,
            IdentitySettings().Tokens.EmailConfirmationTokenProvider);
    }

    private static TOptions ResolveOptions<TOptions>()
        where TOptions : class, new()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Kvitton"] = "Server=.;Database=Kvitton;Trusted_Connection=True;",
            })
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDataProtection();
        services.AddKvittonPersistence(configuration);
        services.AddKvittonIdentity(configuration);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<TOptions>>().Value;
    }
}
