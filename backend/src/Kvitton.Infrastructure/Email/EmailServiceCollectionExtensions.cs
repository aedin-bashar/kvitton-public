using Kvitton.Application.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Email;

public static class EmailServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonEmail(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<EmailOptions>()
            .Bind(configuration.GetSection(EmailOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                options => options.Provider is not EmailProvider.Smtp
                    || !string.IsNullOrWhiteSpace(options.SmtpHost),
                "Email:SmtpHost is required when Email:Provider is 'Smtp'.")
            .Validate(
                options => options.Provider is not EmailProvider.Smtp || options.SmtpPort is not null,
                "Email:SmtpPort is required when Email:Provider is 'Smtp'. There is deliberately " +
                "no default: 25 is an unencrypted local relay, 587 is submission with STARTTLS, " +
                "and 465 is implicit TLS — three different security postures to guess between.")
            .Validate(
                options => string.IsNullOrWhiteSpace(options.Password)
                    || !string.IsNullOrWhiteSpace(options.UserName),
                "Email:Password is set but Email:UserName is not. Set both, or neither for a " +
                "relay that wants no authentication.")
            .Validate(
                options => options.Provider is not EmailProvider.File
                    || !string.IsNullOrWhiteSpace(options.FileDirectory),
                "Email:FileDirectory is required when Email:Provider is 'File'. Point it at a " +
                "disposable folder: every .eml it writes contains a working verification or " +
                "password reset link.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<LoggingEmailSender>();
        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<FileEmailSender>();

        services.AddSingleton<IEmailSender>(provider =>
            provider.GetRequiredService<IOptions<EmailOptions>>().Value.Provider switch
            {
                EmailProvider.Smtp => provider.GetRequiredService<SmtpEmailSender>(),
                EmailProvider.File => provider.GetRequiredService<FileEmailSender>(),

                _ => provider.GetRequiredService<LoggingEmailSender>(),
            });

        return services;
    }
}
