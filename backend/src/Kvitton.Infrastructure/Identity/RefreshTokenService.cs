using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Kvitton.Application.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Identity;

internal sealed record RefreshTokenLink(Guid Id, Guid? ReplacedByTokenId, Guid? SessionKey = null);

internal sealed record LiveRefreshToken(
    Guid Id,
    byte[] TokenHash,
    string? DeviceLabel,
    string CreatedByIp,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    bool IsPersistent);

public sealed class RefreshTokenService : IRefreshTokenService
{
    private const int TokenBytes = 32;

    private const int DeviceLabelMaxLength = 120;

    private const int IpMaxLength = 45;

    private readonly KvittonDbContext _context;
    private readonly IOptionsMonitor<RefreshTokenOptions> _options;
    private readonly TimeProvider _timeProvider;

    public RefreshTokenService(
        KvittonDbContext context,
        IOptionsMonitor<RefreshTokenOptions> options,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _context = context;
        _options = options;
        _timeProvider = timeProvider;
    }

    public Task<bool> IsActiveAsync(Guid userId, Guid sessionKey, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        return _context.RefreshTokens.AnyAsync(token => token.UserId == userId &&
            token.SessionKey == sessionKey && token.RevokedAtUtc == null && token.ExpiresAtUtc > now,
            cancellationToken);
    }

    public async Task<IssuedRefreshToken> IssueAsync(
        Guid userId,
        bool isPersistent,
        string createdByIp,
        string? deviceLabel,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(createdByIp);

        var issuedAt = _timeProvider.GetUtcNow();
        var expiresAt = ExpiryFor(_options.CurrentValue, isPersistent, issuedAt);

        var value = CreateTokenValue();

        var sessionKey = Guid.NewGuid();
        _context.RefreshTokens.Add(new RefreshToken
        {
            SessionKey = sessionKey,
            UserId = userId,
            TokenHash = Hash(value),
            CreatedAtUtc = issuedAt,
            ExpiresAtUtc = expiresAt,
            CreatedByIp = Truncate(createdByIp, IpMaxLength),
            DeviceLabel = string.IsNullOrWhiteSpace(deviceLabel)
                ? null
                : Truncate(deviceLabel, DeviceLabelMaxLength),
            IsPersistent = isPersistent,
        });

        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new IssuedRefreshToken(value, expiresAt, isPersistent, sessionKey);
    }

    public async Task<RefreshTokenRotationResult> RotateAsync(
        string presentedToken,
        string callerIp,
        string? deviceLabel,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentedToken);
        ArgumentNullException.ThrowIfNull(callerIp);

        var presentedHash = Hash(presentedToken);
        var now = _timeProvider.GetUtcNow();

        var presented = await _context.RefreshTokens
            .SingleOrDefaultAsync(token => token.TokenHash == presentedHash, cancellationToken)
            .ConfigureAwait(false);

        if (presented is null)
        {
            return RefreshTokenRotationResult.NotFound();
        }

        if (presented.RevokedAtUtc is not null)
        {
            var revocation = await RevokeFamilyAsync(
                    presented.UserId,
                    presented.Id,
                    presentedTokenId: null,
                    now,
                    cancellationToken)
                .ConfigureAwait(false);

            return RefreshTokenRotationResult.Reused(presented.UserId, revocation.RevokedTokenCount);
        }

        if (presented.ExpiresAtUtc <= now)
        {
            return RefreshTokenRotationResult.Expired(presented.UserId);
        }

        return await RotateLiveTokenAsync(presented, callerIp, deviceLabel, now, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<RefreshTokenRotationResult> RotateLiveTokenAsync(
        RefreshToken presented,
        string callerIp,
        string? deviceLabel,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var expiresAt = ExpiryFor(_options.CurrentValue, presented.IsPersistent, now);
        var value = CreateTokenValue();

        var replacement = new RefreshToken
        {
            SessionKey = presented.SessionKey ?? presented.Id,
            UserId = presented.UserId,
            TokenHash = Hash(value),
            CreatedAtUtc = now,
            ExpiresAtUtc = expiresAt,
            CreatedByIp = Truncate(callerIp, IpMaxLength),
            DeviceLabel = string.IsNullOrWhiteSpace(deviceLabel)
                ? null
                : Truncate(deviceLabel, DeviceLabelMaxLength),

            IsPersistent = presented.IsPersistent,
        };

        await using var transaction = await _context.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        _context.RefreshTokens.Add(replacement);

        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var rotated = await _context.RefreshTokens
            .Where(token => token.Id == presented.Id && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(token => token.RevokedAtUtc, now)
                    .SetProperty(token => token.ReplacedByTokenId, replacement.Id),
                cancellationToken)
            .ConfigureAwait(false);

        if (rotated == 0)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);

            _context.Entry(replacement).State = EntityState.Detached;

            return RefreshTokenRotationResult.NotFound();
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return RefreshTokenRotationResult.Success(
            presented.UserId,
            new IssuedRefreshToken(value, expiresAt, presented.IsPersistent, replacement.SessionKey.Value));
    }

    public async Task<IReadOnlyList<RefreshTokenSession>> GetSessionsAsync(
        Guid userId,
        string? presentedToken,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();

        var live = await _context.RefreshTokens
            .Where(token =>
                token.UserId == userId
                && token.RevokedAtUtc == null
                && token.ExpiresAtUtc > now)
            .Select(token => new LiveRefreshToken(
                token.Id,
                token.TokenHash,
                token.DeviceLabel,
                token.CreatedByIp,
                token.CreatedAtUtc,
                token.ExpiresAtUtc,
                token.IsPersistent))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return Describe(live, HashOrNull(presentedToken));
    }

    public async Task<SessionRevocationResult> RevokeSessionAsync(
        Guid userId,
        Guid sessionId,
        string? presentedToken,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();

        Guid? presentedTokenId = null;

        if (HashOrNull(presentedToken) is { } presentedHash)
        {
            presentedTokenId = await _context.RefreshTokens
                .Where(token => token.TokenHash == presentedHash)
                .Select(token => (Guid?)token.Id)
                .SingleOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        return await RevokeFamilyAsync(userId, sessionId, presentedTokenId, now, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<SessionRevocationResult> RevokeSessionByTokenAsync(
        string presentedToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentedToken);

        var presentedHash = Hash(presentedToken);
        var now = _timeProvider.GetUtcNow();

        var presented = await _context.RefreshTokens
            .Where(token => token.TokenHash == presentedHash)
            .Select(token => new { token.Id, token.UserId })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (presented is null)
        {
            return SessionRevocationResult.Nothing;
        }

        return await RevokeFamilyAsync(
                presented.UserId,
                presented.Id,
                presented.Id,
                now,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> RevokeAllSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();

        return await _context.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(token => token.RevokedAtUtc, now),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> RevokeOtherSessionsAsync(
        Guid userId,
        string? presentedToken,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();

        var links = await _context.RefreshTokens
            .Where(token => token.UserId == userId)
            .Select(token => new RefreshTokenLink(token.Id, token.ReplacedByTokenId, token.SessionKey))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var keep = new List<Guid>();
        Guid? keptKey = null;

        if (HashOrNull(presentedToken) is { } presentedHash)
        {
            var currentId = await _context.RefreshTokens
                .Where(token => token.TokenHash == presentedHash && token.UserId == userId)
                .Select(token => (Guid?)token.Id)
                .SingleOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (currentId is { } id)
            {
                keep.AddRange(FamilyOf(id, links));
                keptKey = links.FirstOrDefault(link => link.Id == id)?.SessionKey ?? id;
            }
        }

        return await _context.RefreshTokens
            .Where(token =>
                token.UserId == userId
                && token.RevokedAtUtc == null
                && !keep.Contains(token.Id)
                && (keptKey == null || token.SessionKey != keptKey))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(token => token.RevokedAtUtc, now),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<SessionRevocationResult> RevokeFamilyAsync(
        Guid userId,
        Guid tokenId,
        Guid? presentedTokenId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var links = await _context.RefreshTokens
            .Where(token => token.UserId == userId)
            .Select(token => new RefreshTokenLink(token.Id, token.ReplacedByTokenId, token.SessionKey))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var family = FamilyOf(tokenId, links);
        // Include replacements created between reading the chain and executing the update.
        var sessionKey = links.FirstOrDefault(link => link.Id == tokenId)?.SessionKey ?? tokenId;

        var revoked = await _context.RefreshTokens
            .Where(token =>
                token.UserId == userId
                && (family.Contains(token.Id) || token.SessionKey == sessionKey)
                && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(token => token.RevokedAtUtc, now),
                cancellationToken)
            .ConfigureAwait(false);

        return new SessionRevocationResult(
            revoked,
            presentedTokenId is { } presented && family.Contains(presented));
    }

    internal static IReadOnlyList<RefreshTokenSession> Describe(
        IEnumerable<LiveRefreshToken> live,
        byte[]? presentedHash)
    {
        ArgumentNullException.ThrowIfNull(live);

        return
        [
            .. live
                .Select(token => new RefreshTokenSession(
                    token.Id,
                    token.DeviceLabel,
                    token.CreatedByIp,
                    token.CreatedAtUtc,
                    token.ExpiresAtUtc,
                    token.IsPersistent,

                    presentedHash is not null && token.TokenHash.SequenceEqual(presentedHash)))
                .OrderByDescending(session => session.IsCurrent)
                .ThenByDescending(session => session.LastActiveAtUtc),
        ];
    }

    internal static IReadOnlyList<Guid> FamilyOf(
        Guid tokenId,
        IReadOnlyCollection<RefreshTokenLink> links)
    {
        ArgumentNullException.ThrowIfNull(links);

        var neighbours = new Dictionary<Guid, List<Guid>>();

        foreach (var link in links)
        {
            if (link.ReplacedByTokenId is not { } child)
            {
                continue;
            }

            Connect(neighbours, link.Id, child);
            Connect(neighbours, child, link.Id);
        }

        var family = new HashSet<Guid> { tokenId };
        var pending = new Queue<Guid>([tokenId]);

        while (pending.TryDequeue(out var current))
        {
            if (!neighbours.TryGetValue(current, out var adjacent))
            {
                continue;
            }

            foreach (var next in adjacent)
            {
                if (family.Add(next))
                {
                    pending.Enqueue(next);
                }
            }
        }

        return [.. family];
    }

    private static void Connect(Dictionary<Guid, List<Guid>> neighbours, Guid from, Guid to)
    {
        if (!neighbours.TryGetValue(from, out var adjacent))
        {
            adjacent = [];
            neighbours[from] = adjacent;
        }

        adjacent.Add(to);
    }

    internal static string CreateTokenValue() =>
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    internal static byte[] Hash(string tokenValue) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(tokenValue));

    private static byte[]? HashOrNull(string? tokenValue) =>
        string.IsNullOrWhiteSpace(tokenValue) ? null : Hash(tokenValue);

    internal static DateTimeOffset ExpiryFor(
        RefreshTokenOptions options,
        bool isPersistent,
        DateTimeOffset issuedAt) =>
        isPersistent
            ? issuedAt.AddDays(options.PersistentDays)
            : issuedAt.AddHours(options.SessionHours);

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
