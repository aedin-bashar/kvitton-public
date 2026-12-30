using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Email;
using Kvitton.Application.Profile;

namespace Kvitton.Application.Admin;

internal sealed class SendAdminTestEmailHandler
    : IRequestHandler<SendAdminTestEmail, Result<AdminTestEmailOutcome>>
{
    private readonly IEmailSender _emailSender;
    private readonly IUserProfileStore _profiles;
    private readonly IAuditLog _auditLog;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public SendAdminTestEmailHandler(
        IEmailSender emailSender,
        IUserProfileStore profiles,
        IAuditLog auditLog,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(emailSender);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _emailSender = emailSender;
        _profiles = profiles;
        _auditLog = auditLog;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<AdminTestEmailOutcome>> HandleAsync(
        SendAdminTestEmail request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = _clock.UtcNow;

        var outcome = await SendAsync(request.AdminUserId, request.AdminEmail, cancellationToken)
            .ConfigureAwait(false);

        _auditLog.Add(NewAuditLogEntry.For(
            action: "admin.email.test_sent",
            targetType: "Email",
            targetId: request.AdminEmail,
            detail: outcome.Sent
                ? $"Test email delivered to {request.AdminEmail}."
                : $"Test email to {request.AdminEmail} failed: {outcome.FailureReason}.",
            actorEmail: request.AdminEmail,
            occurredAtUtc: nowUtc,
            actorUserId: request.AdminUserId,
            ipAddress: request.IpAddress));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    private async Task<AdminTestEmailOutcome> SendAsync(
        Guid adminUserId,
        string to,
        CancellationToken cancellationToken)
    {
        try
        {
            var profile = await _profiles.FindAsync(adminUserId, cancellationToken).ConfigureAwait(false);

            await _emailSender
                .SendAsync(Compose(to, profile?.LanguageCode), cancellationToken)
                .ConfigureAwait(false);

            return new AdminTestEmailOutcome(Sent: true, FailureReason: null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new AdminTestEmailOutcome(Sent: false, FailureReason: exception.Message);
        }
    }

    private sealed record Text(string Subject, string Body);

    private static readonly IReadOnlyDictionary<string, Text> Texts = new Dictionary<string, Text>
    {
        [EmailLanguage.Swedish] = new Text(
            "Kvitton – testmejl",
            """
            Hej!

            Det här är ett testmejl från Kvittons adminpanel. Om du ser det här har
            e-postutskicket rätt inställningar.
            """),
        [EmailLanguage.English] = new Text(
            "Kvitton – test email",
            """
            Hi!

            This is a test email from the Kvitton admin panel. If you can see this,
            outgoing mail is configured correctly.
            """),
    };

    private static EmailMessage Compose(string to, string? languageCode)
    {
        var text = Texts[EmailLanguage.Normalize(languageCode)];

        return new(to, text.Subject, text.Body);
    }
}
