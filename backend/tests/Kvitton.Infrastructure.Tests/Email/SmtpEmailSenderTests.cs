using Kvitton.Application.Email;
using Kvitton.Infrastructure.Email;
using MailKit.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Email;

public class SmtpEmailSenderTests
{
    private static readonly EmailMessage Message = new(
        "someone@example.com",
        "Bekräfta din e-postadress",
        "Hej!\n\nhttps://kvitton.example/verify-email?userId=1&token=x\n");

    [Theory]
    [InlineData(587, true, SecureSocketOptions.StartTls)]
    [InlineData(25, false, SecureSocketOptions.None)]
    [InlineData(2525, true, SecureSocketOptions.StartTls)]
    public void The_port_and_the_flag_decide_the_encryption(
        int port,
        bool useStartTls,
        SecureSocketOptions expected)
    {
        Assert.Equal(expected, SmtpEmailSender.SecurityFor(port, useStartTls));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Port_465_is_implicit_tls_whatever_the_flag_says(bool useStartTls)
    {
        Assert.Equal(
            SecureSocketOptions.SslOnConnect,
            SmtpEmailSender.SecurityFor(465, useStartTls));
    }

    [Fact]
    public void Starttls_is_demanded_rather_than_merely_preferred()
    {
        Assert.NotEqual(
            SecureSocketOptions.StartTlsWhenAvailable,
            SmtpEmailSender.SecurityFor(587, useStartTls: true));
    }

    [Fact]
    public async Task A_message_reaches_a_real_smtp_server()
    {
        await using var server = FakeSmtpServer.Start();

        await SenderFor(server.Port, useStartTls: false).SendAsync(Message);

        await server.Finished.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Contains(server.Commands, command => command.StartsWith("EHLO", StringComparison.Ordinal));
        Assert.Contains(server.Commands, command => command.Contains("MAIL FROM", StringComparison.Ordinal));
        Assert.Contains(server.Commands, command => command.Contains("someone@example.com", StringComparison.Ordinal));
        Assert.Contains(server.Commands, command => command.StartsWith("QUIT", StringComparison.Ordinal));

        Assert.NotNull(server.Data);
        Assert.Contains("Subject: ", server.Data, StringComparison.Ordinal);
        Assert.Contains("verify-email", server.Data, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_envelope_sender_is_the_configured_from_address()
    {
        await using var server = FakeSmtpServer.Start();

        await SenderFor(server.Port, useStartTls: false).SendAsync(Message);

        await server.Finished.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Contains(
            server.Commands,
            command => command.Contains("MAIL FROM:<no-reply@kvitton.example>", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Credentials_are_presented_when_they_are_configured()
    {
        await using var server = FakeSmtpServer.Start(advertiseAuth: true);

        await SenderFor(server.Port, useStartTls: false, userName: "apikey", password: "s3cret") // gitleaks:allow
            .SendAsync(Message);

        await server.Finished.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(("apikey", "s3cret"), server.DecodeAuth());
    }

    [Fact]
    public async Task Nothing_is_authenticated_when_no_user_name_is_configured()
    {
        await using var server = FakeSmtpServer.Start(advertiseAuth: true);

        await SenderFor(server.Port, useStartTls: false).SendAsync(Message);

        await server.Finished.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.DoesNotContain(
            server.Commands,
            command => command.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_server_that_is_not_there_throws()
    {
        await using var server = FakeSmtpServer.Start();

        var port = server.Port;

        await server.DisposeAsync();

        await Assert.ThrowsAnyAsync<Exception>(() =>
            SenderFor(port, useStartTls: false).SendAsync(Message));
    }

    private static SmtpEmailSender SenderFor(
        int port,
        bool useStartTls,
        string? userName = null,
        string? password = null) =>
        new(
            new StaticOptionsMonitor(new EmailOptions
            {
                Provider = EmailProvider.Smtp,
                From = "no-reply@kvitton.example",
                AppBaseUrl = "https://kvitton.example",
                SmtpHost = "127.0.0.1",
                SmtpPort = port,
                UseStartTls = useStartTls,
                UserName = userName,
                Password = password,
            }),
            NullLogger<SmtpEmailSender>.Instance);

    private sealed class StaticOptionsMonitor(EmailOptions value) : IOptionsMonitor<EmailOptions>
    {
        public EmailOptions CurrentValue => value;

        public EmailOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<EmailOptions, string?> listener) => null;
    }
}
