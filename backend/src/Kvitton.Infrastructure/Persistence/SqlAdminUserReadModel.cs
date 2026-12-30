using Kvitton.Application.Admin;
using Kvitton.Domain.Quotas;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Quotas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminUserReadModel : IAdminUserReadModel
{
    private readonly KvittonDbContext _context;
    private readonly ReceiptAnalysisQuotaOptions _limits;

    public SqlAdminUserReadModel(
        KvittonDbContext context,
        IOptions<ReceiptAnalysisQuotaOptions> limits)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(limits);

        _context = context;
        _limits = limits.Value;
    }

    public async Task<AdminUserPage> ListAsync(
        AdminUserListCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var users = _context.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var term = criteria.Search.Trim();

            users = users.Where(user => user.Email != null && user.Email.Contains(term));
        }

        if (criteria.Verified is { } verified)
        {
            users = users.Where(user => user.EmailConfirmed == verified);
        }

        if (criteria.LockedOut is { } lockedOut)
        {
            users = lockedOut
                ? users.Where(user => user.LockoutEnd != null && user.LockoutEnd > criteria.NowUtc)
                : users.Where(user => user.LockoutEnd == null || user.LockoutEnd <= criteria.NowUtc);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Role))
        {
            var roleId = await _context.Roles
                .Where(role => role.Name == criteria.Role)
                .Select(role => role.Id)
                .SingleOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            users = users.Where(user =>
                _context.UserRoles.Any(link => link.UserId == user.Id && link.RoleId == roleId));
        }

        var total = await users.CountAsync(cancellationToken).ConfigureAwait(false);

        var projected = users.Select(user => new
        {
            User = user,
            PagesUsed = _context.UserQuotaUsages
                .Where(usage => usage.UserId == user.Id && usage.PeriodKey == criteria.PeriodKey)
                .Select(usage => (int?)usage.PagesUsed)
                .FirstOrDefault(),
            CreatedAtUtc = _context.UserProfiles
                .Where(profile => profile.UserId == user.Id)
                .Select(profile => (DateTimeOffset?)profile.CreatedAtUtc)
                .FirstOrDefault(),
        });

        projected = criteria.Sort switch
        {
            AdminUserSort.PagesUsedDescending => projected
                .OrderByDescending(row => row.PagesUsed ?? 0)
                .ThenBy(row => row.User.Email)
                .ThenBy(row => row.User.Id),
            AdminUserSort.NewestFirst => projected
                .OrderByDescending(row => row.CreatedAtUtc)
                .ThenBy(row => row.User.Id),
            _ => projected
                .OrderBy(row => row.User.Email)
                .ThenBy(row => row.User.Id),
        };

        var pageRows = await projected
            .Skip(criteria.Skip)
            .Take(criteria.Take)
            .Select(row => new
            {
                row.User.Id,
                row.User.Email,
                row.User.UserName,
                row.User.EmailConfirmed,
                row.User.LockoutEnd,
                row.CreatedAtUtc,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var ids = pageRows.Select(row => row.Id).ToList();

        var rolesByUser = await ReadRolesAsync(ids, cancellationToken).ConfigureAwait(false);

        var usageByUser = (await _context.UserQuotaUsages
                .AsNoTracking()
                .Where(usage => usage.PeriodKey == criteria.PeriodKey && ids.Contains(usage.UserId))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(usage => usage.UserId);

        var receiptCountByUser = (await _context.Receipts
                .AsNoTracking()
                .Where(receipt => ids.Contains(receipt.UserId))
                .GroupBy(receipt => receipt.UserId)
                .Select(group => new { UserId = group.Key, Count = group.Count() })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(row => row.UserId, row => row.Count);

        var rows = pageRows
            .Select(row => new AdminUserRow(
                row.Id,
                row.Email ?? row.UserName ?? string.Empty,
                row.EmailConfirmed,
                row.LockoutEnd is { } end && end > criteria.NowUtc,
                row.LockoutEnd,
                rolesByUser.GetValueOrDefault(row.Id, []),
                row.CreatedAtUtc,
                usageByUser.TryGetValue(row.Id, out var usage) ? usage.PagesUsed : 0,
                EffectiveCapOf(usageByUser.GetValueOrDefault(row.Id)),
                receiptCountByUser.GetValueOrDefault(row.Id)))
            .ToArray();

        return new AdminUserPage(rows, total);
    }

    public async Task<AdminUserDetail?> FindAsync(
        Guid userId,
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        var user = await _context.Users
            .AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .Select(candidate => new
            {
                candidate.Id,
                candidate.Email,
                candidate.UserName,
                candidate.EmailConfirmed,
                candidate.LockoutEnd,
                candidate.AccessFailedCount,
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return null;
        }

        var roles = await _context.Roles
            .AsNoTracking()
            .Where(role => _context.UserRoles.Any(link => link.UserId == userId && link.RoleId == role.Id))
            .Select(role => role.Name!)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        roles.Sort(StringComparer.Ordinal);

        var profile = await _context.UserProfiles
            .AsNoTracking()
            .Where(row => row.UserId == userId)
            .Select(row => new AdminUserProfile(
                row.DisplayName,
                row.LanguageCode,
                row.CurrencyCode,
                row.HomeCity,
                row.CreatedAtUtc,
                row.UpdatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var usage = await _context.UserQuotaUsages
            .AsNoTracking()
            .SingleOrDefaultAsync(
                row => row.UserId == userId && row.PeriodKey == periodKey,
                cancellationToken)
            .ConfigureAwait(false);

        var byStatus = await _context.Receipts
            .AsNoTracking()
            .Where(receipt => receipt.UserId == userId)
            .GroupBy(receipt => receipt.Status)
            .Select(group => new AdminUserReceiptStatusCount(group.Key, group.Count()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var defaultPages = _limits.DefaultUserMonthlyPages;

        var quota = new AdminUserQuota(
            periodKey,
            usage?.CapOverride,
            usage?.BonusPages ?? 0,
            usage?.PagesUsed ?? 0,
            usage?.PagesReserved ?? 0,
            usage?.EffectiveCap(defaultPages) ?? defaultPages,
            usage?.AvailablePages(defaultPages) ?? defaultPages);

        return new AdminUserDetail(
            user.Id,
            user.Email ?? user.UserName ?? string.Empty,
            user.EmailConfirmed,
            user.LockoutEnd is { } end && end > nowUtc,
            user.LockoutEnd,
            user.AccessFailedCount,
            roles,
            profile,
            quota,
            byStatus,
            byStatus.Sum(row => row.Count));
    }

    public async Task<AdminUserQuota?> FindQuotaAsync(
        Guid userId,
        string periodKey,
        CancellationToken cancellationToken = default)
    {
        var exists = await _context.Users
            .AsNoTracking()
            .AnyAsync(candidate => candidate.Id == userId, cancellationToken)
            .ConfigureAwait(false);

        if (!exists)
        {
            return null;
        }

        var usage = await _context.UserQuotaUsages
            .AsNoTracking()
            .SingleOrDefaultAsync(
                row => row.UserId == userId && row.PeriodKey == periodKey,
                cancellationToken)
            .ConfigureAwait(false);

        var defaultPages = _limits.DefaultUserMonthlyPages;

        return new AdminUserQuota(
            periodKey,
            usage?.CapOverride,
            usage?.BonusPages ?? 0,
            usage?.PagesUsed ?? 0,
            usage?.PagesReserved ?? 0,
            usage?.EffectiveCap(defaultPages) ?? defaultPages,
            usage?.AvailablePages(defaultPages) ?? defaultPages);
    }

    private int EffectiveCapOf(UserQuotaUsage? usage) =>
        usage?.EffectiveCap(_limits.DefaultUserMonthlyPages) ?? _limits.DefaultUserMonthlyPages;

    private async Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> ReadRolesAsync(
        IReadOnlyList<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<string>>();
        }

        var pairs = await (
            from link in _context.UserRoles.AsNoTracking()
            join role in _context.Roles.AsNoTracking() on link.RoleId equals role.Id
            where userIds.Contains(link.UserId)
            select new { link.UserId, RoleName = role.Name! })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return pairs
            .GroupBy(pair => pair.UserId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(pair => pair.RoleName)
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToArray());
    }
}
