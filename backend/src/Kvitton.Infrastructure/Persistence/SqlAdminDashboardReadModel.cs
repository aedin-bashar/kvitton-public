using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Quotas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminDashboardReadModel : IAdminDashboardReadModel
{
    private const string SubtotalProperty = Configurations.ReceiptConfiguration.SubtotalAmountProperty;

    private const string TaxProperty = Configurations.ReceiptConfiguration.TaxAmountProperty;

    private const string TipProperty = Configurations.ReceiptConfiguration.TipAmountProperty;

    private const string TotalProperty = Configurations.ReceiptConfiguration.TotalAmountProperty;

    private const decimal ToleranceOre = 0.01m;

    private readonly KvittonDbContext _context;
    private readonly ReceiptAnalysisQuotaOptions _limits;

    public SqlAdminDashboardReadModel(
        KvittonDbContext context,
        IOptions<ReceiptAnalysisQuotaOptions> limits)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(limits);

        _context = context;
        _limits = limits.Value;
    }

    public async Task<AdminDashboardData> ReadAsync(
        AdminDashboardCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var users = await ReadUserCountsAsync(criteria.NowUtc, cancellationToken).ConfigureAwait(false);

        var receiptsByStatus = await ReceiptStatusCounts(_context)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var quota = await ReadQuotaGaugeAsync(
                criteria.PeriodKey,
                criteria.NowUtc,
                cancellationToken)
            .ConfigureAwait(false);

        var attempts = await _context.Set<ReceiptProcessingAttempt>()
            .AsNoTracking()
            .Where(attempt => attempt.StartedAtUtc >= criteria.ProcessingWindowStartUtc)
            .Select(attempt => new AdminProcessingAttemptRecord(attempt.StartedAtUtc, attempt.Outcome))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var dataQuality = await ReadDataQualityAsync(cancellationToken).ConfigureAwait(false);

        return new AdminDashboardData(users, receiptsByStatus, quota, attempts, dataQuality);
    }

    private async Task<AdminUserCounts> ReadUserCountsAsync(
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        var total = await _context.Users.CountAsync(cancellationToken).ConfigureAwait(false);

        var verified = await _context.Users
            .CountAsync(user => user.EmailConfirmed, cancellationToken)
            .ConfigureAwait(false);

        var lockedOut = await _context.Users
            .CountAsync(
                user => user.LockoutEnd != null && user.LockoutEnd > nowUtc,
                cancellationToken)
            .ConfigureAwait(false);

        var adminRoleId = await _context.Roles
            .Where(role => role.Name == KvittonRoles.Admin)
            .Select(role => role.Id)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var admins = adminRoleId == Guid.Empty
            ? 0
            : await _context.UserRoles
                .CountAsync(link => link.RoleId == adminRoleId, cancellationToken)
                .ConfigureAwait(false);

        return new AdminUserCounts(total, verified, lockedOut, admins);
    }

    private async Task<AdminQuotaGauge> ReadQuotaGaugeAsync(
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        var period = await _context.AnalysisQuotaPeriods
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.PeriodKey == periodKey, cancellationToken)
            .ConfigureAwait(false)

            ?? AnalysisQuotaPeriod.Open(Guid.NewGuid(), periodKey, _limits.MonthlyPageLimit, nowUtc);

        var usages = await _context.UserQuotaUsages
            .AsNoTracking()
            .Where(usage => usage.PeriodKey == periodKey)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var usersAtCap = usages.Count(usage =>
            usage.PagesUsed + usage.PagesReserved >= usage.EffectiveCap(_limits.DefaultUserMonthlyPages));

        return new AdminQuotaGauge(
            period.LimitPages,
            period.CompletedPages,
            period.ReservedPages,
            period.ProviderReportedExhausted,
            usages.Count,
            usersAtCap);
    }

    private async Task<AdminDataQuality> ReadDataQualityAsync(CancellationToken cancellationToken)
    {
        var confirmed = await ConfirmedReceipts(_context)
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);

        var inconsistent = await ConfirmedReceipts(_context)
            .CountAsync(
                receipt =>
                    EF.Property<decimal?>(receipt, SubtotalProperty) != null
                    && EF.Property<decimal?>(receipt, TaxProperty) != null
                    && EF.Property<decimal?>(receipt, TotalProperty) != null
                    && (EF.Property<decimal?>(receipt, SubtotalProperty)!.Value
                            + EF.Property<decimal?>(receipt, TaxProperty)!.Value
                            + (EF.Property<decimal?>(receipt, TipProperty) ?? 0m)
                            - EF.Property<decimal?>(receipt, TotalProperty)!.Value > ToleranceOre
                        || EF.Property<decimal?>(receipt, SubtotalProperty)!.Value
                            + EF.Property<decimal?>(receipt, TaxProperty)!.Value
                            + (EF.Property<decimal?>(receipt, TipProperty) ?? 0m)
                            - EF.Property<decimal?>(receipt, TotalProperty)!.Value < -ToleranceOre),
                cancellationToken)
            .ConfigureAwait(false);

        var corrected = await ConfirmedReceipts(_context)
            .CountAsync(
                receipt =>
                    EF.Property<bool>(receipt, "MerchantNameWasUserCorrected")
                    || EF.Property<bool>(receipt, "TransactionDateWasUserCorrected")
                    || EF.Property<bool>(receipt, "TransactionTimeWasUserCorrected")
                    || EF.Property<bool>(receipt, "SubtotalWasUserCorrected")
                    || EF.Property<bool>(receipt, "TaxWasUserCorrected")
                    || EF.Property<bool>(receipt, "TipWasUserCorrected")
                    || EF.Property<bool>(receipt, "TotalWasUserCorrected"),
                cancellationToken)
            .ConfigureAwait(false);

        return new AdminDataQuality(confirmed, inconsistent, corrected);
    }

    internal static IQueryable<Receipt> ConfirmedReceipts(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .AsNoTracking()
            .Where(receipt => receipt.Status == ReceiptStatus.Confirmed);
    }

    internal static IQueryable<AdminReceiptStatusCount> ReceiptStatusCounts(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .AsNoTracking()
            .GroupBy(receipt => receipt.Status)
            .Select(group => new AdminReceiptStatusCount(group.Key, group.Count()));
    }
}
