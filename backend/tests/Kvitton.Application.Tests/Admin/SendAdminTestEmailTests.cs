using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Email;
using Kvitton.Application.Profile;
using Kvitton.Application.Tests.Budgets;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class SendAdminTestEmailTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_successful_send_is_reported_and_the_audit_row_says_so()
    {
        var world = new World();

        var result = await world.SendAsync(
            new SendAdminTestEmail(Admin, "chefen@kvitton.test", "203.0.113.1"));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Sent);
        Assert.Null(result.Value.FailureReason);

        var sent = Assert.Single(world.EmailSender.Sent);
        Assert.Equal("chefen@kvitton.test", sent.To);
        Assert.Equal("Kvitton – testmejl", sent.Subject);

        Assert.Equal(1, world.UnitOfWork.Saves);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.email.test_sent", entry.Action);
        Assert.Equal("Email", entry.TargetType);
        Assert.Equal("chefen@kvitton.test", entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
        Assert.Equal("chefen@kvitton.test", entry.ActorEmail);
        Assert.Equal("203.0.113.1", entry.IpAddress);
        Assert.Equal(Now, entry.OccurredAtUtc);
        Assert.Contains("delivered", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_admin_whose_profile_is_english_gets_the_english_message()
    {
        var world = new World();

        world.UserProfileStore.LanguageCode = "en";

        var result = await world.SendAsync(
            new SendAdminTestEmail(Admin, "chefen@kvitton.test", "203.0.113.1"));

        Assert.True(result.Value.Sent);

        var sent = Assert.Single(world.EmailSender.Sent);
        Assert.Equal("Kvitton – test email", sent.Subject);
    }

    [Fact]
    public async Task An_admin_with_no_profile_row_gets_the_swedish_default()
    {
        var world = new World();

        world.UserProfileStore.LanguageCode = null;

        var result = await world.SendAsync(
            new SendAdminTestEmail(Admin, "chefen@kvitton.test", "203.0.113.1"));

        Assert.True(result.Value.Sent);

        var sent = Assert.Single(world.EmailSender.Sent);
        Assert.Equal("Kvitton – testmejl", sent.Subject);
    }

    [Fact]
    public async Task A_failed_send_is_caught_reported_and_still_audited()
    {
        var world = new World();

        world.EmailSender.ThrowOn = new InvalidOperationException("connection refused");

        var result = await world.SendAsync(
            new SendAdminTestEmail(Admin, "chefen@kvitton.test", null));

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.Sent);
        Assert.Equal("connection refused", result.Value.FailureReason);

        Assert.Empty(world.EmailSender.Sent);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Contains("failed", entry.Detail, StringComparison.Ordinal);

        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_operation_cancelled_exception_is_not_caught()
    {
        var world = new World();

        world.EmailSender.ThrowOn = new OperationCanceledException();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => world.SendAsync(new SendAdminTestEmail(Admin, "chefen@kvitton.test", null)));

        Assert.Empty(world.AuditLog.Entries);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_missing_admin_id_is_refused_and_nothing_is_sent()
    {
        var world = new World();

        var result = await world.SendAsync(
            new SendAdminTestEmail(Guid.Empty, "chefen@kvitton.test", null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.EmailSender.Sent);
        Assert.Empty(world.AuditLog.Entries);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    private sealed class FakeEmailSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        public Exception? ThrowOn { get; set; }

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            if (ThrowOn is { } exception)
            {
                throw exception;
            }

            Sent.Add(message);

            return Task.CompletedTask;
        }
    }

    private sealed class FakeUserProfileStore : IUserProfileStore
    {
        public string? LanguageCode { get; set; }

        public Task<StoredUserProfile?> FindAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<StoredUserProfile?>(LanguageCode is null
                ? null
                : new StoredUserProfile(userId, null, LanguageCode, "SEK", null, null, null, null, null));

        public Task<StoredUserProfile?> GetOrCreateAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Sending test email must not create profiles.");

        public Task UpdateAsync(
            StoredUserProfile profile,
            DateTimeOffset updatedAtUtc,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Not needed by these tests.");
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IEmailSender>(EmailSender);
            services.AddSingleton<IUserProfileStore>(UserProfileStore);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeEmailSender EmailSender { get; } = new();

        public FakeUserProfileStore UserProfileStore { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<AdminTestEmailOutcome>> SendAsync(
            SendAdminTestEmail command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
