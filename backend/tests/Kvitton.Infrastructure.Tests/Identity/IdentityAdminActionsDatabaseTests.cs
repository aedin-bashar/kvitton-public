using Kvitton.Application.Identity;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Kvitton.Infrastructure.Time;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Identity;

[Collection(SqlServerCollection.Name)]
public class IdentityAdminActionsDatabaseTests
{
    private readonly SqlServerDatabase _database;

    public IdentityAdminActionsDatabaseTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Locking_writes_a_standing_lockout_and_unlocking_clears_it()
    {
        await using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var userId = await RegisterAsync(identity, "lockme@example.com").ConfigureAwait(true);

        Assert.True(await identity.SetLockoutAsync(userId, DateTimeOffset.MaxValue).ConfigureAwait(true));

        await using (var context = _database.CreateContext())
        {
            var user = await context.Users.AsNoTracking().SingleAsync(row => row.Id == userId).ConfigureAwait(true);
            Assert.True(user.LockoutEnabled);
            Assert.NotNull(user.LockoutEnd);
            Assert.True(user.LockoutEnd > DateTimeOffset.UtcNow.AddYears(100));
        }

        Assert.True(await identity.SetLockoutAsync(userId, lockoutEndUtc: null).ConfigureAwait(true));

        await using (var context = _database.CreateContext())
        {
            var user = await context.Users.AsNoTracking().SingleAsync(row => row.Id == userId).ConfigureAwait(true);
            Assert.Null(user.LockoutEnd);
            Assert.Equal(0, user.AccessFailedCount);
        }
    }

    [RequiresSqlServerFact]
    public async Task Setting_lockout_for_an_unknown_id_reports_not_found()
    {
        await using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();

        Assert.False(await identity.SetLockoutAsync(Guid.NewGuid(), DateTimeOffset.MaxValue).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task Setting_roles_grants_the_missing_ones_and_revokes_the_rest()
    {
        await using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        await SeedRolesAsync(scope).ConfigureAwait(true);

        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var userId = await RegisterAsync(identity, "roles@example.com").ConfigureAwait(true);

        await identity.AddToRoleAsync(userId, KvittonRoles.User).ConfigureAwait(true);

        var result = await identity
            .SetRolesAsync(userId, [KvittonRoles.Admin])
            .ConfigureAwait(true);

        Assert.Equal(RoleChangeOutcome.Succeeded, result.Outcome);

        var roles = await identity.GetRolesAsync(userId).ConfigureAwait(true);
        Assert.Equal([KvittonRoles.Admin], roles);
    }

    [RequiresSqlServerFact]
    public async Task Setting_roles_for_an_unknown_id_reports_not_found()
    {
        await using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();

        var result = await identity
            .SetRolesAsync(Guid.NewGuid(), [KvittonRoles.User])
            .ConfigureAwait(true);

        Assert.Equal(RoleChangeOutcome.UserNotFound, result.Outcome);
    }

    private static async Task<Guid> RegisterAsync(IIdentityService identity, string email)
    {
        var result = await identity.RegisterAsync(email, "Str0ngPassword").ConfigureAwait(true);

        Assert.Equal(RegistrationOutcome.Succeeded, result.Outcome);

        return result.UserId!.Value;
    }

    private static async Task SeedRolesAsync(IServiceScope scope)
    {
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        foreach (var role in KvittonRoles.All)
        {
            if (!await roles.RoleExistsAsync(role).ConfigureAwait(true))
            {
                await roles.CreateAsync(new ApplicationRole { Name = role }).ConfigureAwait(true);
            }
        }
    }

    private ServiceProvider BuildContainer()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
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
