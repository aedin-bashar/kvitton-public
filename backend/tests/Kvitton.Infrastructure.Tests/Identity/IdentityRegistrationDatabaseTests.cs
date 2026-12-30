using Kvitton.Application.Identity;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Kvitton.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Identity;

[Collection(SqlServerCollection.Name)]
public class IdentityRegistrationDatabaseTests
{
    private readonly SqlServerDatabase _database;

    public IdentityRegistrationDatabaseTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_registered_account_gets_exactly_one_profile_row_with_the_spec_defaults()
    {
        await using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();

        var result = await identity
            .RegisterAsync("hemort@example.com", "Str0ngPassword")
            .ConfigureAwait(true);

        Assert.Equal(RegistrationOutcome.Succeeded, result.Outcome);

        var userId = result.UserId!.Value;

        await using var context = _database.CreateContext();

        var profile = await context.UserProfiles
            .AsNoTracking()
            .SingleAsync(row => row.UserId == userId)
            .ConfigureAwait(true);

        Assert.Equal(string.Empty, profile.DisplayName);
        Assert.Equal("sv", profile.LanguageCode);
        Assert.Equal("SEK", profile.CurrencyCode);
        Assert.Null(profile.HomeCity);
        Assert.Null(profile.HomeLatitude);
        Assert.Null(profile.HomeGeocodedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task A_rejected_password_leaves_no_account_and_no_profile_behind()
    {
        await using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();

        await using var context = _database.CreateContext();
        var profilesBefore = await context.UserProfiles.CountAsync();

        var result = await identity
            .RegisterAsync("rejected@example.com", "short")
            .ConfigureAwait(true);

        Assert.Equal(RegistrationOutcome.Rejected, result.Outcome);

        Assert.False(
            await context.Users.AnyAsync(user => user.Email == "rejected@example.com").ConfigureAwait(true));
        Assert.Equal(profilesBefore, await context.UserProfiles.CountAsync().ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task Admin_seeding_provisions_and_preserves_a_single_profile()
    {
        const string email = "profile-admin@example.test";
        await using var provider = BuildContainer(email);
        await IdentitySeeder.SeedAsync(provider);
        await using var context = _database.CreateContext();
        var id = (await context.Users.SingleAsync(user => user.Email == email)).Id;
        var profile = await context.UserProfiles.SingleAsync(row => row.UserId == id);
        Assert.Equal("sv", profile.LanguageCode);
        Assert.Equal("SEK", profile.CurrencyCode);
        profile.DisplayName = "Existing";
        await context.SaveChangesAsync();

        await IdentitySeeder.SeedAsync(provider);
        var saved = await context.UserProfiles.AsNoTracking().SingleAsync(row => row.UserId == id);
        Assert.Equal(profile.Id, saved.Id);
        Assert.Equal("Existing", saved.DisplayName);
    }

    [RequiresSqlServerFact]
    public async Task Concurrent_profile_requests_repair_only_the_requested_account()
    {
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        await using var context = _database.CreateContext();
        context.Users.AddRange(
            new ApplicationUser($"owner-{owner:N}@example.test") { Id = owner },
            new ApplicationUser($"other-{other:N}@example.test") { Id = other });
        await context.SaveChangesAsync();

        await using var second = _database.CreateContext();
        var store = new SqlUserProfileStore(context);
        var results = await Task.WhenAll(store.GetOrCreateAsync(owner), new SqlUserProfileStore(second).GetOrCreateAsync(owner));
        Assert.All(results, row => Assert.Equal(owner, row!.UserId));
        Assert.Equal(1, await context.UserProfiles.CountAsync(row => row.UserId == owner));
        Assert.Null(await store.FindAsync(other));
        Assert.Null(await store.GetOrCreateAsync(Guid.NewGuid()));
    }

    private ServiceProvider BuildContainer(string? adminEmail = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:AdminEmail"] = adminEmail,
                ["Seed:AdminPassword"] = adminEmail is null ? null : "Str0ngPassword",
                ["ConnectionStrings:Kvitton"] = _database.ConnectionString,
            })
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDataProtection();
        services.AddKvittonPersistence(configuration);
        services.AddKvittonTime();
        services.AddKvittonIdentity(configuration);

        return services.BuildServiceProvider(validateScopes: true);
    }
}
