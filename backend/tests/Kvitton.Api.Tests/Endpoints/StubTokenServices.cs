using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.Endpoints;

internal sealed class StubAccessTokenIssuer : IAccessTokenIssuer
{
    public DateTimeOffset ExpiresAtUtc { get; set; } = new(2026, 7, 29, 12, 15, 0, TimeSpan.Zero);

    public IReadOnlyList<string>? IssuedRoles { get; private set; }

    public bool? IssuedEmailVerified { get; private set; }

    public AccessToken Issue(
        Guid userId,
        string email,
        IReadOnlyList<string> roles,
        bool emailVerified,
        Guid sessionKey = default)
    {
        IssuedRoles = roles;
        IssuedEmailVerified = emailVerified;

        return new AccessToken("access-token-value", ExpiresAtUtc);
    }
}

internal sealed class StubRefreshTokenService : IRefreshTokenService
{
    public DateTimeOffset ExpiresAtUtc { get; set; } = new(2026, 8, 28, 12, 0, 0, TimeSpan.Zero);

    public bool? IssuedPersistent { get; private set; }

    public string? IssuedIp { get; private set; }

    public string? IssuedDeviceLabel { get; private set; }

    public bool WasCalled { get; private set; }

    public RefreshTokenRotationResult RotationResult { get; set; } =
        RefreshTokenRotationResult.NotFound();

    public List<string> RotatedTokens { get; } = [];

    public string? RotatedIp { get; private set; }

    public string? RotatedDeviceLabel { get; private set; }

    public Task<bool> IsActiveAsync(Guid userId, Guid sessionKey, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IssuedRefreshToken> IssueAsync(
        Guid userId,
        bool isPersistent,
        string createdByIp,
        string? deviceLabel,
        CancellationToken cancellationToken = default)
    {
        WasCalled = true;
        IssuedPersistent = isPersistent;
        IssuedIp = createdByIp;
        IssuedDeviceLabel = deviceLabel;

        return Task.FromResult(new IssuedRefreshToken("refresh-token-value", ExpiresAtUtc, isPersistent));
    }

    public IReadOnlyList<RefreshTokenSession> Sessions { get; set; } = [];

    public SessionRevocationResult RevocationResult { get; set; } = SessionRevocationResult.Nothing;

    public Guid? ListedUserId { get; private set; }

    public string? ListedPresentedToken { get; private set; }

    public bool SessionsWereListed { get; private set; }

    public List<(Guid UserId, Guid SessionId, string? PresentedToken)> RevokedSessions { get; } = [];

    public List<string> RevokedTokens { get; } = [];

    public List<Guid> RevokedAllFor { get; } = [];

    public int RevokeAllCount { get; set; }

    public Task<int> RevokeAllSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        RevokedAllFor.Add(userId);

        return Task.FromResult(RevokeAllCount);
    }

    public List<(Guid UserId, string? PresentedToken)> RevokedOthersFor { get; } = [];

    public int RevokeOthersCount { get; set; }

    public Task<int> RevokeOtherSessionsAsync(
        Guid userId,
        string? presentedToken,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        RevokedOthersFor.Add((userId, presentedToken));

        return Task.FromResult(RevokeOthersCount);
    }

    public Task<RefreshTokenRotationResult> RotateAsync(
        string presentedToken,
        string callerIp,
        string? deviceLabel,
        CancellationToken cancellationToken = default)
    {
        RotatedTokens.Add(presentedToken);
        RotatedIp = callerIp;
        RotatedDeviceLabel = deviceLabel;

        return Task.FromResult(RotationResult);
    }

    public Task<IReadOnlyList<RefreshTokenSession>> GetSessionsAsync(
        Guid userId,
        string? presentedToken,
        CancellationToken cancellationToken = default)
    {
        SessionsWereListed = true;
        ListedUserId = userId;
        ListedPresentedToken = presentedToken;

        return Task.FromResult(Sessions);
    }

    public Task<SessionRevocationResult> RevokeSessionAsync(
        Guid userId,
        Guid sessionId,
        string? presentedToken,
        CancellationToken cancellationToken = default)
    {
        RevokedSessions.Add((userId, sessionId, presentedToken));

        return Task.FromResult(RevocationResult);
    }

    public Task<SessionRevocationResult> RevokeSessionByTokenAsync(
        string presentedToken,
        CancellationToken cancellationToken = default)
    {
        RevokedTokens.Add(presentedToken);

        return Task.FromResult(RevocationResult);
    }
}

internal sealed class StubCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }

    public string? Email { get; set; }

    public bool IsAdmin { get; set; }

    public bool EmailVerified { get; set; }
}

internal sealed class StubEmailVerificationSender : IEmailVerificationSender
{
    public List<string> SentTo { get; } = [];

    public Exception? Throws { get; set; }

    public Task SendAsync(string email, CancellationToken cancellationToken = default)
    {
        SentTo.Add(email);

        return Throws is null ? Task.CompletedTask : Task.FromException(Throws);
    }
}

internal sealed class StubPasswordResetSender : IPasswordResetSender
{
    public List<string> SentTo { get; } = [];

    public Exception? Throws { get; set; }

    public Task SendAsync(string email, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        SentTo.Add(email);

        return Throws is null ? Task.CompletedTask : Task.FromException(Throws);
    }
}
