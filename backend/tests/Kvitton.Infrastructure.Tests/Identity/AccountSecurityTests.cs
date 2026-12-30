using Kvitton.Application.Email;
using Kvitton.Application.Identity;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Kvitton.Infrastructure.Time;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OtpNet;

namespace Kvitton.Infrastructure.Tests.Identity;

[Collection(SqlServerCollection.Name)]
public sealed class AccountSecurityTests(SqlServerDatabase database)
{
    private const string Password = "ExamplePass123";
    private static readonly LoginContext Browser = new(Guid.NewGuid(), null);

    private sealed class Mail : IEmailSender
    {
        public List<EmailMessage> Messages { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private ServiceProvider Services()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Kvitton"] = database.ConnectionString,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddKvittonPersistence(config);
        services.AddKvittonTime();
        services.AddKvittonIdentity(config);
        services.AddKvittonRefreshTokens(config);
        services.AddSingleton<IEmailSender, Mail>();
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static async Task<ApplicationUser> CreateAsync(IServiceProvider scope)
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var user = new ApplicationUser(email) { Email = email, EmailConfirmed = true };
        var users = scope.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        return user;
    }

    [RequiresSqlServerFact]
    public async Task Browser_alerts_and_password_changes_do_not_create_an_activity_feed()
    {
        await using var services = Services();
        using var scope = services.CreateScope();
        var user = await CreateAsync(scope.ServiceProvider);
        var other = await CreateAsync(scope.ServiceProvider);
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var security = scope.ServiceProvider.GetRequiredService<IAccountSecurity>();
        var mail = (Mail)scope.ServiceProvider.GetRequiredService<IEmailSender>();

        await identity.CheckPasswordAsync(user.Email!, "wrong", Browser);
        Assert.Empty(mail.Messages);
        await identity.CheckPasswordAsync(user.Email!, Password, Browser);
        await identity.CheckPasswordAsync(user.Email!, Password, Browser);
        Assert.Single(mail.Messages);
        await identity.CheckPasswordAsync(user.Email!, Password, Browser with { BrowserId = Guid.NewGuid() });
        await identity.ChangePasswordAsync(user.Id, Password, "OtherPass123");
        await identity.PasswordChangedAsync(user.Id, default);
        Assert.Equal(3, mail.Messages.Count);
        Assert.All(mail.Messages, message => Assert.Equal(user.Email, message.To));
        var result = await security.ReadAsync(user.Id, default);
        Assert.NotNull(result!.PasswordChangedAtUtc);
        Assert.Null((await security.ReadAsync(other.Id, default))!.PasswordChangedAtUtc);
        var context = scope.ServiceProvider.GetRequiredService<KvittonDbContext>();
        var markers = await context.SecurityEvents.Where(e => e.UserId == user.Id).ToListAsync();
        Assert.Equal(2, markers.Count);
        Assert.All(markers, marker =>
        {
            Assert.Equal("browser", marker.Kind);
            Assert.Null(marker.DeviceLabel);
        });
    }

    [RequiresSqlServerFact]
    public async Task Second_factor_is_required_and_recovery_codes_are_single_use()
    {
        await using var services = Services();
        using var scope = services.CreateScope();
        var user = await CreateAsync(scope.ServiceProvider);
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await users.ResetAuthenticatorKeyAsync(user)).Succeeded);
        Assert.True((await users.SetTwoFactorEnabledAsync(user, true)).Succeeded);
        var recovery = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 1);
        var authenticator = new Totp(Base32Encoding.ToBytes((await users.GetAuthenticatorKeyAsync(user))!));
        var code = authenticator.ComputeTotp();
        Assert.Equal(PasswordSignInOutcome.SecondFactorRequired,
            (await identity.CheckPasswordAsync(user.Email!, Password, Browser)).Outcome);
        var appLogin = Browser with { Code = code };
        Assert.Equal(PasswordSignInOutcome.Succeeded, (await identity.CheckPasswordAsync(user.Email!, Password, appLogin)).Outcome);
        Assert.Equal(PasswordSignInOutcome.InvalidCredentials, (await identity.CheckPasswordAsync(user.Email!, Password, appLogin)).Outcome);
        var login = Browser with { Code = Assert.Single(recovery!) };
        Assert.Equal(PasswordSignInOutcome.Succeeded, (await identity.CheckPasswordAsync(user.Email!, Password, login)).Outcome);
        Assert.Equal(PasswordSignInOutcome.InvalidCredentials, (await identity.CheckPasswordAsync(user.Email!, Password, login)).Outcome);
    }

    [RequiresSqlServerFact]
    public async Task Session_binding_survives_rotation_and_ends_on_revocation()
    {
        await using var services = Services();
        using var scope = services.CreateScope();
        var user = await CreateAsync(scope.ServiceProvider);
        var sessions = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();
        var first = await sessions.IssueAsync(user.Id, false, "local", "Test");
        var rotated = await sessions.RotateAsync(first.Value, "local", "Test");
        Assert.Equal(first.SessionKey, rotated.Token!.SessionKey);
        Assert.True(await sessions.IsActiveAsync(user.Id, first.SessionKey, default));
        Assert.False(await sessions.IsActiveAsync(Guid.NewGuid(), first.SessionKey, default));
        await sessions.RevokeAllSessionsAsync(user.Id);
        Assert.False(await sessions.IsActiveAsync(user.Id, first.SessionKey, default));
    }
}
