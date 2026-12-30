using Kvitton.Application.Email;
using Kvitton.Infrastructure.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Email;

public class EmailRegistrationTests
{
    private static readonly Dictionary<string, string?> Valid = new()
    {
        ["Email:Provider"] = "Log",
        ["Email:From"] = "no-reply@kvitton.local",
        ["Email:AppBaseUrl"] = "https://kvitton.example",
    };

    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddKvittonEmail(configuration);

        return services.BuildServiceProvider();
    }

    private static Dictionary<string, string?> Without(string key, Dictionary<string, string?>? from = null)
    {
        var settings = new Dictionary<string, string?>(from ?? Valid);

        settings.Remove(key);

        return settings;
    }

    private static Dictionary<string, string?> File() =>
        new(Valid)
        {
            ["Email:Provider"] = "File",
            ["Email:FileDirectory"] = "mail",
        };

    private static EmailOptions Read(ServiceProvider provider) =>
        provider.GetRequiredService<IOptions<EmailOptions>>().Value;

    [Fact]
    public void A_configured_section_binds_and_resolves_a_sender()
    {
        using var provider = Build(Valid);

        var options = Read(provider);

        Assert.Equal(EmailProvider.Log, options.Provider);
        Assert.Equal("no-reply@kvitton.local", options.From);
        Assert.Equal("https://kvitton.example", options.AppBaseUrl);

        Assert.IsType<LoggingEmailSender>(provider.GetRequiredService<IEmailSender>());
    }

    [Fact]
    public void An_absent_provider_is_a_failure_rather_than_a_default()
    {
        using var provider = Build(Without("Email:Provider"));

        var failure = Assert.Throws<OptionsValidationException>(() => Read(provider));

        Assert.Contains("Provider", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Email:From")]
    [InlineData("Email:AppBaseUrl")]
    public void Every_field_something_reads_is_required(string key)
    {
        using var provider = Build(Without(key));

        Assert.Throws<OptionsValidationException>(() => Read(provider));
    }

    [Fact]
    public void A_base_url_that_is_not_a_url_is_refused()
    {
        var settings = new Dictionary<string, string?>(Valid)
        {
            ["Email:AppBaseUrl"] = "kvitton.example",
        };

        using var provider = Build(settings);

        Assert.Throws<OptionsValidationException>(() => Read(provider));
    }

    [Fact]
    public void File_resolves_the_file_sender()
    {
        using var provider = Build(File());

        Assert.IsType<FileEmailSender>(provider.GetRequiredService<IEmailSender>());
    }

    [Fact]
    public void File_requires_a_directory_to_write_to()
    {
        using var provider = Build(Without("Email:FileDirectory", File()));

        var failure = Assert.Throws<OptionsValidationException>(() => Read(provider));

        Assert.Contains("FileDirectory", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_file_directory_is_ignored_when_another_transport_is_selected()
    {
        using var provider = Build(Valid);

        Assert.IsType<LoggingEmailSender>(provider.GetRequiredService<IEmailSender>());
    }

    [Fact]
    public void Smtp_resolves_the_smtp_sender_rather_than_the_log_one()
    {
        using var provider = Build(Smtp());

        Assert.IsType<SmtpEmailSender>(provider.GetRequiredService<IEmailSender>());
    }

    [Fact]
    public void The_log_sender_is_still_what_Log_resolves_to()
    {
        using var provider = Build(Valid);

        Assert.IsType<LoggingEmailSender>(provider.GetRequiredService<IEmailSender>());
    }

    [Theory]
    [InlineData("Email:SmtpHost")]
    [InlineData("Email:SmtpPort")]
    public void Smtp_requires_a_host_and_a_port(string key)
    {
        using var provider = Build(SmtpWithout(key));

        var failure = Assert.Throws<OptionsValidationException>(() => Read(provider));

        Assert.Contains(key["Email:".Length..], failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_smtp_settings_are_ignored_when_the_log_sender_is_selected()
    {
        var settings = new Dictionary<string, string?>(Valid)
        {
            ["Email:SmtpHost"] = "",
            ["Email:SmtpPort"] = "",
        };

        using var provider = Build(settings);

        Assert.IsType<LoggingEmailSender>(provider.GetRequiredService<IEmailSender>());
    }

    [Fact]
    public void A_port_outside_the_legal_range_is_refused()
    {
        var settings = new Dictionary<string, string?>(Smtp())
        {
            ["Email:SmtpPort"] = "70000",
        };

        using var provider = Build(settings);

        Assert.Throws<OptionsValidationException>(() => Read(provider));
    }

    [Fact]
    public void Starttls_is_on_unless_it_is_switched_off()
    {
        using var provider = Build(Smtp());

        Assert.True(Read(provider).UseStartTls);
    }

    [Fact]
    public void A_password_without_a_user_name_is_refused()
    {
        var settings = new Dictionary<string, string?>(Smtp())
        {
            ["Email:Password"] = "not-a-real-password", // gitleaks:allow
        };

        using var provider = Build(settings);

        var failure = Assert.Throws<OptionsValidationException>(() => Read(provider));

        Assert.Contains("UserName", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Neither_credential_is_required_because_a_local_relay_wants_none()
    {
        using var provider = Build(Smtp());

        var options = Read(provider);

        Assert.Null(options.UserName);
        Assert.Null(options.Password);
    }

    private static Dictionary<string, string?> Smtp() =>
        new(Valid)
        {
            ["Email:Provider"] = "Smtp",
            ["Email:SmtpHost"] = "smtp.example",
            ["Email:SmtpPort"] = "587",
        };

    private static Dictionary<string, string?> SmtpWithout(string key)
    {
        var settings = Smtp();

        settings.Remove(key);

        return settings;
    }

    [Fact]
    public void A_misspelled_provider_is_refused()
    {
        var settings = new Dictionary<string, string?>(Valid)
        {
            ["Email:Provider"] = "smtpp",
        };

        using var provider = Build(settings);

        Assert.ThrowsAny<Exception>(() => Read(provider));
    }
}
