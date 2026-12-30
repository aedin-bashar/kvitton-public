using Kvitton.Application.Identity;
using Kvitton.Application.Profile;
using Kvitton.Infrastructure.Email;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Time;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Identity;

public class IdentityRegistrationTests
{
    private static ServiceProvider BuildContainer()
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
        services.AddKvittonEmail(EmailConfiguration());

        services.AddKvittonTime();

        services.AddKvittonIdentity(configuration);

        return services.BuildServiceProvider(validateScopes: true);
    }

    private static IConfiguration EmailConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Provider"] = "Log",
                ["Email:From"] = "no-reply@kvitton.local",
                ["Email:AppBaseUrl"] = "https://kvitton.local",
            })
            .Build();

    [Fact]
    public void The_kvitton_abstractions_resolve()
    {
        using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        Assert.IsType<CurrentUser>(scope.ServiceProvider.GetRequiredService<ICurrentUser>());
        Assert.IsType<IdentityService>(scope.ServiceProvider.GetRequiredService<IIdentityService>());

        Assert.IsType<EmailVerificationSender>(
            scope.ServiceProvider.GetRequiredService<IEmailVerificationSender>());

        Assert.IsType<PasswordResetSender>(
            scope.ServiceProvider.GetRequiredService<IPasswordResetSender>());
    }

    [Fact]
    public void The_profile_store_resolves()
    {
        using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        Assert.IsType<SqlUserProfileStore>(
            scope.ServiceProvider.GetRequiredService<IUserProfileStore>());
    }

    [Fact]
    public void The_password_reset_token_provider_resolves()
    {
        using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<PasswordResetTokenProvider<ApplicationUser>>());
    }

    [Fact]
    public void The_identity_managers_resolve()
    {
        using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>());
    }

    [Fact]
    public void The_identity_stores_are_backed_by_the_kvitton_context()
    {
        using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        var store = scope.ServiceProvider.GetRequiredService<IUserStore<ApplicationUser>>();

        Assert.Contains(typeof(KvittonDbContext), store.GetType().GetGenericArguments());
    }

    [Fact]
    public void The_roles_the_spec_names_are_the_roles_that_exist()
    {
        Assert.Equal(["User", "Admin"], KvittonRoles.All);
    }
}
