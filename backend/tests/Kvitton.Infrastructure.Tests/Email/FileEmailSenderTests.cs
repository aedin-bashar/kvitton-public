using Kvitton.Application.Email;
using Kvitton.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Email;

public sealed class FileEmailSenderTests : IDisposable
{
    private static readonly DateTimeOffset Instant = new(2026, 7, 30, 9, 41, 12, 345, TimeSpan.Zero);

    private static readonly EmailMessage Message = new(
        "someone@example.com",
        "Bekräfta din e-postadress",
        "Hej!\n\nhttps://kvitton.example/verify-email?userId=1&token=x\n");

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "kvitton-p115-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_file_name_leads_with_a_sortable_timestamp()
    {
        var name = FileEmailSender.FileNameFor(Instant, "someone@example.com", "abc12345");

        Assert.Equal("20260730-094112-345-someone@example.com-abc12345.eml", name);
    }

    [Theory]
    [InlineData("../../../etc/passwd@example.com")]
    [InlineData(@"..\..\windows\system32@example.com")]
    [InlineData("/etc/cron.d/evil@example.com")]
    [InlineData(@"C:\Windows\Temp\x@example.com")]
    [InlineData("a/b@example.com")]
    [InlineData("..")]
    [InlineData("")]
    public void A_recipient_cannot_choose_a_directory(string recipient)
    {
        var name = FileEmailSender.FileNameFor(Instant, recipient, "abc12345");

        Assert.DoesNotContain('/', name);
        Assert.DoesNotContain('\\', name);
        Assert.DoesNotContain(':', name);

        Assert.Equal(name, Path.GetFileName(name));
        Assert.False(Path.IsPathRooted(name));

        var root = Path.GetFullPath(_directory);
        var combined = Path.GetFullPath(Path.Combine(root, name));

        Assert.StartsWith(root + Path.DirectorySeparatorChar, combined, StringComparison.Ordinal);
        Assert.Equal(root, Path.GetDirectoryName(combined));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("...")]
    [InlineData("")]
    [InlineData(".")]
    public void An_address_that_sanitises_to_nothing_gets_a_placeholder(string recipient)
    {
        Assert.Equal("unknown", FileEmailSender.SanitiseRecipient(recipient));
    }

    [Fact]
    public void Separators_become_underscores_rather_than_disappearing()
    {
        Assert.Equal("____", FileEmailSender.SanitiseRecipient("////"));
    }

    [Fact]
    public void A_long_address_is_truncated_so_the_path_stays_within_windows_limits()
    {
        var recipient = new string('a', 300) + "@example.com";

        Assert.Equal(64, FileEmailSender.SanitiseRecipient(recipient).Length);
    }

    [Fact]
    public void Ordinary_addresses_are_left_alone()
    {
        Assert.Equal(
            "first.last-name_x@sub.example.com",
            FileEmailSender.SanitiseRecipient("first.last-name_x@sub.example.com"));
    }

    [Fact]
    public async Task A_message_is_written_as_a_readable_eml_file()
    {
        await SenderFor(Instant).SendAsync(Message);

        var file = Assert.Single(Directory.GetFiles(_directory, "*.eml"));

        var read = MimeKit.MimeMessage.Load(file);

        Assert.Equal("someone@example.com", read.To.Mailboxes.Single().Address);
        Assert.Equal("no-reply@kvitton.example", read.From.Mailboxes.Single().Address);
        Assert.Equal("Bekräfta din e-postadress", read.Subject);
        Assert.Contains("verify-email", read.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_directory_is_created_when_it_does_not_exist()
    {
        Assert.False(Directory.Exists(_directory));

        await SenderFor(Instant).SendAsync(Message);

        Assert.True(Directory.Exists(_directory));
    }

    [Fact]
    public async Task Two_messages_in_the_same_millisecond_do_not_overwrite_each_other()
    {
        var sender = SenderFor(Instant);

        await sender.SendAsync(Message);
        await sender.SendAsync(Message);

        Assert.Equal(2, Directory.GetFiles(_directory, "*.eml").Length);
    }

    [Fact]
    public async Task Nothing_is_written_outside_the_configured_directory()
    {
        var hostile = new EmailMessage("a/b/escaped@example.com", Message.Subject, Message.Body);

        await SenderFor(Instant).SendAsync(hostile);

        Assert.Single(Directory.GetFiles(_directory, "*.eml"));

        var parent = Directory.GetParent(_directory)!.FullName;

        Assert.Empty(Directory.GetFiles(parent, "*escaped*"));
        Assert.False(Directory.Exists(Path.Combine(_directory, "a")));
    }

    [Fact]
    public async Task A_malformed_recipient_is_refused_before_anything_is_written()
    {
        var hostile = new EmailMessage("../escaped@example.com", Message.Subject, Message.Body);

        await Assert.ThrowsAnyAsync<Exception>(() => SenderFor(Instant).SendAsync(hostile));

        Assert.False(Directory.Exists(_directory));
    }

    private FileEmailSender SenderFor(DateTimeOffset instant) =>
        new(
            new StaticOptionsMonitor(new EmailOptions
            {
                Provider = EmailProvider.File,
                From = "no-reply@kvitton.example",
                AppBaseUrl = "https://kvitton.example",
                FileDirectory = _directory,
            }),
            new FixedTimeProvider(instant),
            NullLogger<FileEmailSender>.Instance);

    private sealed class StaticOptionsMonitor(EmailOptions value) : IOptionsMonitor<EmailOptions>
    {
        public EmailOptions CurrentValue => value;

        public EmailOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<EmailOptions, string?> listener) => null;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
