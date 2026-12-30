using Kvitton.Application.Identity;
using Kvitton.Application.Profile;
using Kvitton.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Identity;

internal enum AdminSeedAction
{
    Skip,

    EnsureRole,

    Create,

    MissingPassword,
}

public static class IdentitySeeder
{
    private const string LoggerCategory = "Kvitton.Infrastructure.Identity.IdentitySeeder";

    internal static AdminSeedAction DecideAdminAction(string? email, string? password, bool accountExists)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return AdminSeedAction.Skip;
        }

        if (accountExists)
        {
            return AdminSeedAction.EnsureRole;
        }

        return string.IsNullOrWhiteSpace(password)
            ? AdminSeedAction.MissingPassword
            : AdminSeedAction.Create;
    }

    public static async Task SeedAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        using var scope = services.CreateScope();

        var logger = scope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(LoggerCategory);

        await SeedRolesAsync(scope.ServiceProvider, logger, cancellationToken).ConfigureAwait(false);
        await SeedAdminAsync(scope.ServiceProvider, logger, cancellationToken).ConfigureAwait(false);
    }

    private static async Task SeedRolesAsync(
        IServiceProvider scoped,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var roles = scoped.GetRequiredService<RoleManager<ApplicationRole>>();

        var created = new List<string>();

        foreach (var role in KvittonRoles.All)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await roles.RoleExistsAsync(role).ConfigureAwait(false))
            {
                continue;
            }

            var result = await roles.CreateAsync(new ApplicationRole { Name = role }).ConfigureAwait(false);

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create the '{role}' role: {Describe(result)}. Roles are required " +
                    "(spec §8.1) and the API must not run without them.");
            }

            created.Add(role);
        }

        if (created.Count > 0)
        {
            logger.LogInformation("Seeded {RoleCount} role(s): {Roles}.", created.Count, string.Join(", ", created));
        }
        else
        {
            logger.LogDebug("All {RoleCount} roles already exist.", KvittonRoles.All.Count);
        }
    }

    private static async Task SeedAdminAsync(
        IServiceProvider scoped,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var options = scoped.GetRequiredService<IOptions<SeedOptions>>().Value;
        var users = scoped.GetRequiredService<UserManager<ApplicationUser>>();

        var email = options.AdminEmail?.Trim();

        var existing = string.IsNullOrWhiteSpace(email)
            ? null
            : await users.FindByEmailAsync(email).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        switch (DecideAdminAction(email, options.AdminPassword, existing is not null))
        {
            case AdminSeedAction.Skip:
                logger.LogInformation(
                    "No admin seeded: Seed:AdminEmail is not configured. Set it, with " +
                    "Seed:AdminPassword, on any environment that needs one (spec §8.2).");

                return;

            case AdminSeedAction.MissingPassword:
                throw new InvalidOperationException(
                    "Seed:AdminEmail is configured but no account exists for it and " +
                    "Seed:AdminPassword is not set, so the admin cannot be created. Supply the " +
                    "password (a user secret locally, Seed__AdminPassword on deploy) or clear " +
                    "Seed:AdminEmail if this environment needs no admin.");

            case AdminSeedAction.EnsureRole:
                await GrantAdminRoleAsync(users, existing!, logger).ConfigureAwait(false);
                await EnsureProfileAsync(scoped, existing!.Id, cancellationToken).ConfigureAwait(false);

                return;

            case AdminSeedAction.Create:
            default:
                await CreateAdminAsync(scoped, users, email!, options.AdminPassword!, logger, cancellationToken)
                    .ConfigureAwait(false);

                return;
        }
    }

    private static async Task EnsureProfileAsync(IServiceProvider scoped, Guid userId, CancellationToken cancellationToken)
    {
        var profiles = scoped.GetRequiredService<IUserProfileStore>();
        if (await profiles.GetOrCreateAsync(userId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new InvalidOperationException("The seeded admin account could not be found while provisioning its profile.");
        }
    }

    private static async Task CreateAdminAsync(
        IServiceProvider scoped,
        UserManager<ApplicationUser> users,
        string email,
        string password,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var context = scoped.GetRequiredService<KvittonDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);
        var admin = new ApplicationUser
        {
            UserName = email,
            Email = email,

            EmailConfirmed = true,
        };

        var result = await users.CreateAsync(admin, password).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create the seeded admin account: {Describe(result)}. The password " +
                "must satisfy the same policy as any other (spec §8.1).");
        }

        await GrantAdminRoleAsync(users, admin, logger, created: true).ConfigureAwait(false);
        await EnsureProfileAsync(scoped, admin.Id, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task GrantAdminRoleAsync(
        UserManager<ApplicationUser> users,
        ApplicationUser admin,
        ILogger logger,
        bool created = false)
    {
        if (await users.IsInRoleAsync(admin, KvittonRoles.Admin).ConfigureAwait(false))
        {
            logger.LogDebug("The seeded admin {UserId} already holds the Admin role.", admin.Id);

            return;
        }

        var result = await users.AddToRoleAsync(admin, KvittonRoles.Admin).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not grant the '{KvittonRoles.Admin}' role to the seeded admin: " +
                $"{Describe(result)}.");
        }

        logger.LogInformation(
            created
                ? "Created the seeded admin account {UserId} and granted it the Admin role."
                : "Granted the Admin role to the existing seeded admin account {UserId}.",
            admin.Id);
    }

    private static string Describe(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(error => error.Description));
}
