using Kvitton.Application.Admin;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Quotas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminQuotaReadModel : IAdminQuotaReadModel
{
    private readonly KvittonDbContext _context;
    private readonly ReceiptAnalysisQuotaOptions _limits;

    public SqlAdminQuotaReadModel(
        KvittonDbContext context,
        IOptions<ReceiptAnalysisQuotaOptions> limits)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(limits);

        _context = context;
        _limits = limits.Value;
    }

    public async Task<AdminQuotaData> ReadAsync(
        AdminQuotaReadCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var period = await _context.AnalysisQuotaPeriods
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.PeriodKey == criteria.PeriodKey, cancellationToken)
            .ConfigureAwait(false)

            ?? AnalysisQuotaPeriod.Open(Guid.NewGuid(), criteria.PeriodKey, _limits.MonthlyPageLimit, criteria.NowUtc);

        var usages = await _context.UserQuotaUsages
            .AsNoTracking()
            .Where(usage => usage.PeriodKey == criteria.PeriodKey)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var defaultPages = _limits.DefaultUserMonthlyPages;

        var usersAtCap = usages.Count(usage =>
            usage.PagesUsed + usage.PagesReserved >= usage.EffectiveCap(defaultPages));

        var global = new AdminQuotaGauge(
            period.LimitPages,
            period.CompletedPages,
            period.ReservedPages,
            period.ProviderReportedExhausted,
            usages.Count,
            usersAtCap);

        var usageUserIds = usages.Select(usage => usage.UserId).ToArray();

        var emailsByUser = await ReadEmailsAsync(usageUserIds, cancellationToken).ConfigureAwait(false);
        var rolesByUser = await ReadRolesAsync(usageUserIds, cancellationToken).ConfigureAwait(false);

        var waitingCountByUser = (await _context.Receipts
                .AsNoTracking()
                .Where(receipt =>
                    receipt.Status == ReceiptStatus.WaitingForQuota
                    && usageUserIds.Contains(receipt.UserId))
                .GroupBy(receipt => receipt.UserId)
                .Select(group => new { UserId = group.Key, Count = group.Count() })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(row => row.UserId, row => row.Count);

        var users = usages
            .OrderByDescending(usage => usage.PagesUsed)
            .ThenBy(usage => emailsByUser.GetValueOrDefault(usage.UserId, string.Empty))
            .ThenBy(usage => usage.UserId)
            .Select(usage => new AdminQuotaUserRow(
                usage.UserId,
                emailsByUser.GetValueOrDefault(usage.UserId, string.Empty),
                rolesByUser.GetValueOrDefault(usage.UserId, []),
                usage.PagesUsed,
                usage.PagesReserved,
                usage.CapOverride,
                usage.BonusPages,
                usage.EffectiveCap(defaultPages),
                waitingCountByUser.GetValueOrDefault(usage.UserId)))
            .ToArray();

        var waitingQueue = await ReadWaitingQueueAsync(cancellationToken).ConfigureAwait(false);

        return new AdminQuotaData(global, users, waitingQueue);
    }

    private async Task<IReadOnlyList<AdminQuotaWaitingRow>> ReadWaitingQueueAsync(
        CancellationToken cancellationToken)
    {
        var rows = await _context.Receipts
            .AsNoTracking()
            .Where(receipt => receipt.Status == ReceiptStatus.WaitingForQuota)
            .OrderBy(receipt => receipt.WaitingSinceUtc)
            .ThenBy(receipt => receipt.Id)
            .Select(receipt => new
            {
                receipt.Id,
                receipt.UserId,
                Email = _context.Users
                    .Where(user => user.Id == receipt.UserId)
                    .Select(user => user.Email)
                    .FirstOrDefault(),
                receipt.WaitingSinceUtc,
                receipt.WaitingReason,
                receipt.NextAutomaticRetryAtUtc,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(row => new AdminQuotaWaitingRow(
            row.Id,
            row.UserId,
            row.Email ?? string.Empty,

            row.WaitingSinceUtc!.Value,
            row.WaitingReason!.Value,
            row.NextAutomaticRetryAtUtc))];
    }

    private async Task<IReadOnlyDictionary<Guid, string>> ReadEmailsAsync(
        IReadOnlyList<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var rows = await _context.Users
            .AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .Select(user => new { user.Id, user.Email, user.UserName })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(row => row.Id, row => row.Email ?? row.UserName ?? string.Empty);
    }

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
