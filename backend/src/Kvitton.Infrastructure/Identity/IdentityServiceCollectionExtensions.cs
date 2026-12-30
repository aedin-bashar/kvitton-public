using Kvitton.Application.Identity;
using Kvitton.Application.Privacy;
using Kvitton.Application.Reminders;
using Kvitton.Infrastructure.Notifications;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Privacy;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Identity;

public static class IdentityServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonIdentity(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var identitySettings = configuration
            .GetSection(KvittonIdentityOptions.SectionName)
            .Get<KvittonIdentityOptions>() ?? new KvittonIdentityOptions();

        services.Configure<IdentityOptions>(options => ConfigureIdentity(options, identitySettings));
        services.Configure<DataProtectionTokenProviderOptions>(ConfigureTokenProvider);

        services
            .AddOptions<KvittonIdentityOptions>()
            .Bind(configuration.GetSection(KvittonIdentityOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<SeedOptions>()
            .Bind(configuration.GetSection(SeedOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpContextAccessor();

        services.AddAuthentication();

        services
            .AddIdentityCore<ApplicationUser>()
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<KvittonDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders()

            .AddTokenProvider<PasswordResetTokenProvider<ApplicationUser>>(
                KvittonTokenProviders.PasswordReset);

        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<AccountSecurity>();
        services.AddScoped<IAccountSecurity>(provider => provider.GetRequiredService<AccountSecurity>());

        services.AddScoped<IAccountEraser, AccountEraser>();

        services.AddScoped<IEmailVerificationSender, EmailVerificationSender>();
        services.AddScoped<IPasswordResetSender, PasswordResetSender>();

        services.AddScoped<IExpiryReminderNotifier, ExpiryReminderNotifier>();

        AddVerifiedEmailPolicy(services, identitySettings);

        return services;
    }

    private static void AddVerifiedEmailPolicy(IServiceCollection services, KvittonIdentityOptions settings)
    {
        services
            .AddAuthorizationBuilder()
            .AddPolicy(KvittonPolicies.VerifiedEmail, policy =>
            {
                policy.RequireAuthenticatedUser();

                if (settings.RequireConfirmedEmail)
                {
                    policy.RequireClaim(JwtClaimNames.EmailVerified, "true");
                }
            });
    }

    private static void ConfigureIdentity(IdentityOptions options, KvittonIdentityOptions settings)
    {
        options.Password.RequiredLength = 10;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireDigit = true;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredUniqueChars = 1;

        options.User.RequireUniqueEmail = true;

        options.SignIn.RequireConfirmedEmail = false;

        options.Lockout.MaxFailedAccessAttempts = settings.MaxFailedAttempts;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(settings.LockoutMinutes);

        options.Lockout.AllowedForNewUsers = true;

        options.Tokens.PasswordResetTokenProvider = KvittonTokenProviders.PasswordReset;
    }

    private static void ConfigureTokenProvider(DataProtectionTokenProviderOptions options) =>
        options.TokenLifespan = TimeSpan.FromHours(24);
}
