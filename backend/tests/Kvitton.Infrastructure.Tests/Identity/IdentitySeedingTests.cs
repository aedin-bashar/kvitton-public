using Kvitton.Application.Identity;
using Kvitton.Infrastructure.Email;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Identity;

public class IdentitySeedingTests
{
    private const string AdminEmail = "admin@kvitton.example";

    private const string AdminPassword = "Kvitton2026admin"; // gitleaks:allow

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_admin_email_seeds_no_admin(string? email)
    {
        Assert.Equal(
            AdminSeedAction.Skip,
            IdentitySeeder.DecideAdminAction(email, AdminPassword, accountExists: false));
    }

    [Fact]
    public void An_admin_email_with_a_password_and_no_account_creates_one()
    {
        Assert.Equal(
            AdminSeedAction.Create,
            IdentitySeeder.DecideAdminAction(AdminEmail, AdminPassword, accountExists: false));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_admin_that_cannot_be_created_is_fatal_rather_than_skipped(string? password)
    {
        Assert.Equal(
            AdminSeedAction.MissingPassword,
            IdentitySeeder.DecideAdminAction(AdminEmail, password, accountExists: false));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(AdminPassword)]
    public void An_existing_admin_needs_no_password_at_all(string? password)
    {
        Assert.Equal(
            AdminSeedAction.EnsureRole,
            IdentitySeeder.DecideAdminAction(AdminEmail, password, accountExists: true));
    }

    [Fact]
    public void An_existing_account_is_never_reported_as_needing_creation()
    {
        foreach (var password in new[] { null, "", "   ", AdminPassword })
        {
            var action = IdentitySeeder.DecideAdminAction(AdminEmail, password, accountExists: true);

            Assert.NotEqual(AdminSeedAction.Create, action);
            Assert.NotEqual(AdminSeedAction.MissingPassword, action);
        }
    }

    [Fact]
    public void The_seed_section_binds()
    {
        var options = Resolve(new Dictionary<string, string?>
        {
            ["Seed:AdminEmail"] = AdminEmail,
            ["Seed:AdminPassword"] = AdminPassword,
        });

        Assert.Equal(AdminEmail, options.AdminEmail);
        Assert.Equal(AdminPassword, options.AdminPassword);
    }

    [Fact]
    public void An_absent_seed_section_is_valid()
    {
        var options = Resolve([]);

        Assert.Null(options.AdminEmail);
        Assert.Null(options.AdminPassword);
    }

    [Fact]
    public void A_malformed_admin_email_stops_the_host()
    {
        var failure = Assert.Throws<OptionsValidationException>(() => Resolve(new Dictionary<string, string?>
        {
            ["Seed:AdminEmail"] = "not-an-email",
            ["Seed:AdminPassword"] = AdminPassword,
        }));

        Assert.Contains("AdminEmail", failure.Message, StringComparison.Ordinal);
    }

    private static SeedOptions Resolve(Dictionary<string, string?> settings)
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
        services.AddKvittonEmail(EmailConfiguration());
        services.AddKvittonIdentity(configuration);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<SeedOptions>>().Value;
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
}
