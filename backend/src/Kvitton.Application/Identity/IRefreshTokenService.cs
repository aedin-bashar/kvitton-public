namespace Kvitton.Application.Identity;

public sealed record IssuedRefreshToken(string Value, DateTimeOffset ExpiresAtUtc, bool IsPersistent, Guid SessionKey = default);

public enum RefreshTokenRotationOutcome
{
    Succeeded,

    NotFound,

    Expired,

    Reused,
}

public sealed record RefreshTokenRotationResult(
    RefreshTokenRotationOutcome Outcome,
    Guid? UserId,
    IssuedRefreshToken? Token,
    int RevokedTokenCount)
{
    public static RefreshTokenRotationResult Success(Guid userId, IssuedRefreshToken token) =>
        new(RefreshTokenRotationOutcome.Succeeded, userId, token, 0);

    public static RefreshTokenRotationResult NotFound() =>
        new(RefreshTokenRotationOutcome.NotFound, null, null, 0);

    public static RefreshTokenRotationResult Expired(Guid userId) =>
        new(RefreshTokenRotationOutcome.Expired, userId, null, 0);

    public static RefreshTokenRotationResult Reused(Guid userId, int revokedTokenCount) =>
        new(RefreshTokenRotationOutcome.Reused, userId, null, revokedTokenCount);
}

public sealed record RefreshTokenSession(
    Guid SessionId,
    string? DeviceLabel,
    string CreatedByIp,
    DateTimeOffset LastActiveAtUtc,
    DateTimeOffset ExpiresAtUtc,
    bool IsPersistent,
    bool IsCurrent);

public sealed record SessionRevocationResult(int RevokedTokenCount, bool EndedCurrentSession)
{
    public static SessionRevocationResult Nothing { get; } = new(0, false);
}

public interface IRefreshTokenService
{
    public Task<bool> IsActiveAsync(Guid userId, Guid sessionKey, CancellationToken cancellationToken);

    public Task<IssuedRefreshToken> IssueAsync(
        Guid userId,
        bool isPersistent,
        string createdByIp,
        string? deviceLabel,
        CancellationToken cancellationToken = default);

    public Task<RefreshTokenRotationResult> RotateAsync(
        string presentedToken,
        string callerIp,
        string? deviceLabel,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<RefreshTokenSession>> GetSessionsAsync(
        Guid userId,
        string? presentedToken,
        CancellationToken cancellationToken = default);

    public Task<SessionRevocationResult> RevokeSessionAsync(
        Guid userId,
        Guid sessionId,
        string? presentedToken,
        CancellationToken cancellationToken = default);

    public Task<SessionRevocationResult> RevokeSessionByTokenAsync(
        string presentedToken,
        CancellationToken cancellationToken = default);

    public Task<int> RevokeAllSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<int> RevokeOtherSessionsAsync(
        Guid userId,
        string? presentedToken,
        CancellationToken cancellationToken = default);
}
