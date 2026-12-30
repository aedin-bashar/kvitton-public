using Kvitton.Application.Identity;

namespace Kvitton.Api.Tests.AuthFlow;

internal sealed class FakeRefreshToken
{
    public Guid Id { get; } = Guid.NewGuid();

    public required Guid FamilyId { get; init; }

    public required Guid UserId { get; init; }

    public required string Value { get; init; }

    public required DateTimeOffset ExpiresAtUtc { get; set; }

    public required bool IsPersistent { get; init; }

    public required string CreatedByIp { get; init; }

    public string? DeviceLabel { get; init; }

    public required DateTimeOffset CreatedAtUtc { get; init; }

    public bool IsRevoked { get; set; }

    public bool IsLiveAt(DateTimeOffset now) => !IsRevoked && ExpiresAtUtc > now;
}

internal sealed class FakeRefreshTokenService : IRefreshTokenService
{
    private readonly Lock _gate = new();
    private readonly List<FakeRefreshToken> _tokens = [];
    private int _issued;

    private static readonly TimeSpan PersistentLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);

    public Task<bool> IsActiveAsync(Guid userId, Guid sessionKey, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_tokens.Any(t => t.UserId == userId && t.FamilyId == sessionKey && t.IsLiveAt(DateTimeOffset.UtcNow)));
        }
    }

    public Task<IssuedRefreshToken> IssueAsync(
        Guid userId,
        bool isPersistent,
        string createdByIp,
        string? deviceLabel,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(Append(userId, Guid.NewGuid(), isPersistent, createdByIp, deviceLabel));
        }
    }

    public Task<RefreshTokenRotationResult> RotateAsync(
        string presentedToken,
        string callerIp,
        string? deviceLabel,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var presented = Find(presentedToken);

            if (presented is null)
            {
                return Task.FromResult(RefreshTokenRotationResult.NotFound());
            }

            if (presented.IsRevoked)
            {
                var revoked = RevokeFamily(presented.FamilyId);

                return Task.FromResult(
                    RefreshTokenRotationResult.Reused(presented.UserId, revoked));
            }

            if (presented.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            {
                return Task.FromResult(RefreshTokenRotationResult.Expired(presented.UserId));
            }

            presented.IsRevoked = true;

            var replacement = Append(
                presented.UserId,
                presented.FamilyId,
                presented.IsPersistent,
                callerIp,
                deviceLabel);

            return Task.FromResult(
                RefreshTokenRotationResult.Success(presented.UserId, replacement));
        }
    }

    public Task<IReadOnlyList<RefreshTokenSession>> GetSessionsAsync(
        Guid userId,
        string? presentedToken,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;

            IReadOnlyList<RefreshTokenSession> sessions =
            [
                .. _tokens
                    .Where(token => token.UserId == userId && token.IsLiveAt(now))
                    .Select(token => new RefreshTokenSession(
                        token.Id,
                        token.DeviceLabel,
                        token.CreatedByIp,

                        token.CreatedAtUtc,
                        token.ExpiresAtUtc,
                        token.IsPersistent,
                        string.Equals(token.Value, presentedToken, StringComparison.Ordinal)))

                    .OrderByDescending(session => session.IsCurrent)
                    .ThenByDescending(session => session.LastActiveAtUtc),
            ];

            return Task.FromResult(sessions);
        }
    }

    public Task<SessionRevocationResult> RevokeSessionAsync(
        Guid userId,
        Guid sessionId,
        string? presentedToken,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var target = _tokens.Find(token => token.Id == sessionId && token.UserId == userId);

            if (target is null)
            {
                return Task.FromResult(SessionRevocationResult.Nothing);
            }

            var endedCurrent = presentedToken is not null && _tokens.Exists(token =>
                token.FamilyId == target.FamilyId &&
                string.Equals(token.Value, presentedToken, StringComparison.Ordinal));

            return Task.FromResult(
                new SessionRevocationResult(RevokeFamily(target.FamilyId), endedCurrent));
        }
    }

    public Task<SessionRevocationResult> RevokeSessionByTokenAsync(
        string presentedToken,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var target = Find(presentedToken);

            if (target is null)
            {
                return Task.FromResult(SessionRevocationResult.Nothing);
            }

            return Task.FromResult(
                new SessionRevocationResult(RevokeFamily(target.FamilyId), EndedCurrentSession: true));
        }
    }

    public Task<int> RevokeAllSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;
            var revoked = 0;

            foreach (var token in _tokens.Where(token => token.UserId == userId && token.IsLiveAt(now)))
            {
                token.IsRevoked = true;
                revoked++;
            }

            return Task.FromResult(revoked);
        }
    }

    public Task<int> RevokeOtherSessionsAsync(
        Guid userId,
        string? presentedToken,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;

            var keptFamily = Find(presentedToken)?.FamilyId;
            var revoked = 0;

            foreach (var token in _tokens.Where(token =>
                token.UserId == userId && token.IsLiveAt(now) && token.FamilyId != keptFamily))
            {
                token.IsRevoked = true;
                revoked++;
            }

            return Task.FromResult(revoked);
        }
    }

    public void ExpireEverySession()
    {
        lock (_gate)
        {
            foreach (var token in _tokens.Where(token => !token.IsRevoked))
            {
                token.ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
            }
        }
    }

    public int LiveSessionCount(Guid userId)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;

            return _tokens.Count(token => token.UserId == userId && token.IsLiveAt(now));
        }
    }

    private FakeRefreshToken? Find(string? value) =>
        string.IsNullOrEmpty(value)
            ? null
            : _tokens.Find(token => string.Equals(token.Value, value, StringComparison.Ordinal));

    private IssuedRefreshToken Append(
        Guid userId,
        Guid familyId,
        bool isPersistent,
        string createdByIp,
        string? deviceLabel)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAtUtc = now + (isPersistent ? PersistentLifetime : SessionLifetime);

        var token = new FakeRefreshToken
        {
            FamilyId = familyId,
            UserId = userId,

            Value = $"refresh-token-{++_issued}",
            ExpiresAtUtc = expiresAtUtc,
            IsPersistent = isPersistent,
            CreatedByIp = createdByIp,
            DeviceLabel = deviceLabel,
            CreatedAtUtc = now,
        };

        _tokens.Add(token);

        return new IssuedRefreshToken(token.Value, expiresAtUtc, isPersistent, familyId);
    }

    private int RevokeFamily(Guid familyId)
    {
        var now = DateTimeOffset.UtcNow;
        var revoked = 0;

        foreach (var token in _tokens.Where(token => token.FamilyId == familyId && token.IsLiveAt(now)))
        {
            token.IsRevoked = true;
            revoked++;
        }

        return revoked;
    }
}
