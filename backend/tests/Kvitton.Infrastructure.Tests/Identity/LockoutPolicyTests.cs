using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Identity;

public class LockoutPolicyTests
{
    [Fact]
    public void Five_failed_attempts_lock_an_account()
    {
        Assert.Equal(5, Lockout().MaxFailedAccessAttempts);
    }

    [Fact]
    public void A_locked_account_stays_locked_for_fifteen_minutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(15), Lockout().DefaultLockoutTimeSpan);
    }

    [Fact]
    public void The_lockout_window_is_not_Identitys_default()
    {
        Assert.NotEqual(TimeSpan.FromMinutes(5), Lockout().DefaultLockoutTimeSpan);
    }

    [Fact]
    public void Accounts_are_locked_out_from_the_moment_they_are_created()
    {
        Assert.True(Lockout().AllowedForNewUsers);
    }

    [Fact]
    public void Both_numbers_come_from_configuration()
    {
        var lockout = Lockout(new Dictionary<string, string?>
        {
            ["Identity:MaxFailedAttempts"] = "3",
            ["Identity:LockoutMinutes"] = "60",
        });

        Assert.Equal(3, lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromHours(1), lockout.DefaultLockoutTimeSpan);
    }

    [Theory]
    [InlineData("Identity:MaxFailedAttempts", "0")]
    [InlineData("Identity:MaxFailedAttempts", "500")]
    [InlineData("Identity:LockoutMinutes", "0")]
    [InlineData("Identity:LockoutMinutes", "-15")]
    [InlineData("Identity:LockoutMinutes", "10080")]
    public void A_lockout_policy_that_protects_nothing_stops_the_host(string key, string value)
    {
        var failure = Assert.Throws<OptionsValidationException>(
            () => Resolve(new Dictionary<string, string?> { [key] = value }));

        Assert.Contains(key.Split(':')[1], failure.Message, StringComparison.Ordinal);
    }

    private static LockoutOptions Lockout(Dictionary<string, string?>? settings = null)
    {
        using var provider = BuildContainer(settings ?? []);

        return provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Lockout;
    }

    private static KvittonIdentityOptions Resolve(Dictionary<string, string?> settings)
    {
        using var provider = BuildContainer(settings);

        return provider.GetRequiredService<IOptions<KvittonIdentityOptions>>().Value;
    }

    private static ServiceProvider BuildContainer(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(settings)
            {
                ["ConnectionStrings:Kvitton"] = "Server=.;Database=Kvitton;Trusted_Connection=True;",
            })
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDataProtection();
        services.AddKvittonPersistence(configuration);
        services.AddKvittonIdentity(configuration);

        return services.BuildServiceProvider();
    }
}
