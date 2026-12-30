using System.Security.Claims;
using Kvitton.Application.Identity;
using Kvitton.Infrastructure.Email;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Identity;

public class VerifiedEmailPolicyTests
{
    private static IAuthorizationService Build(bool? requireConfirmedEmail = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Kvitton"] = "Server=.;Database=Kvitton;Trusted_Connection=True;",
        };

        if (requireConfirmedEmail is { } required)
        {
            settings["Identity:RequireConfirmedEmail"] = required ? "true" : "false";
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDataProtection();
        services.AddKvittonPersistence(configuration);
        services.AddKvittonEmail(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Provider"] = "Log",
                ["Email:From"] = "no-reply@kvitton.local",
                ["Email:AppBaseUrl"] = "https://kvitton.example",
            })
            .Build());
        services.AddKvittonIdentity(configuration);

        return services.BuildServiceProvider().GetRequiredService<IAuthorizationService>();
    }

    private static ClaimsPrincipal Caller(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, "Bearer"));

    private static Claim Verified(string value) => new("email_verified", value);

    [Fact]
    public async Task A_verified_caller_is_allowed()
    {
        var authorization = Build();

        var result = await authorization.AuthorizeAsync(
            Caller(Verified("true")),
            resource: null,
            KvittonPolicies.VerifiedEmail);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task An_unverified_caller_is_refused()
    {
        var authorization = Build();

        var result = await authorization.AuthorizeAsync(
            Caller(Verified("false")),
            resource: null,
            KvittonPolicies.VerifiedEmail);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task A_token_without_the_claim_at_all_is_refused()
    {
        var authorization = Build();

        var result = await authorization.AuthorizeAsync(
            Caller(new Claim("sub", Guid.NewGuid().ToString())),
            resource: null,
            KvittonPolicies.VerifiedEmail);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused()
    {
        var authorization = Build();

        var result = await authorization.AuthorizeAsync(
            new ClaimsPrincipal(new ClaimsIdentity()),
            resource: null,
            KvittonPolicies.VerifiedEmail);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task The_requirement_is_on_without_being_configured()
    {
        var authorization = Build(requireConfirmedEmail: null);

        var result = await authorization.AuthorizeAsync(
            Caller(Verified("false")),
            resource: null,
            KvittonPolicies.VerifiedEmail);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Switching_the_requirement_off_still_demands_a_signed_in_caller()
    {
        var authorization = Build(requireConfirmedEmail: false);

        var unverified = await authorization.AuthorizeAsync(
            Caller(Verified("false")),
            resource: null,
            KvittonPolicies.VerifiedEmail);

        var anonymous = await authorization.AuthorizeAsync(
            new ClaimsPrincipal(new ClaimsIdentity()),
            resource: null,
            KvittonPolicies.VerifiedEmail);

        Assert.True(unverified.Succeeded);
        Assert.False(anonymous.Succeeded);
    }

    [Fact]
    public async Task The_claim_value_the_issuer_writes_is_the_value_the_policy_accepts()
    {
        var authorization = Build();

        var result = await authorization.AuthorizeAsync(
            Caller(Verified("True")),
            resource: null,
            KvittonPolicies.VerifiedEmail);

        Assert.False(result.Succeeded);
    }
}
