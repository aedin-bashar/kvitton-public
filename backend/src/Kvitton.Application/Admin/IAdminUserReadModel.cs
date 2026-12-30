using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

public interface IAdminUserReadModel
{
    public Task<AdminUserPage> ListAsync(
        AdminUserListCriteria criteria,
        CancellationToken cancellationToken = default);

    public Task<AdminUserDetail?> FindAsync(
        Guid userId,
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default);

    public Task<AdminUserQuota?> FindQuotaAsync(
        Guid userId,
        string periodKey,
        CancellationToken cancellationToken = default);
}

public sealed record AdminUserListCriteria(
    string? Search,
    bool? Verified,
    bool? LockedOut,
    string? Role,
    AdminUserSort Sort,
    string PeriodKey,
    DateTimeOffset NowUtc,
    int Skip,
    int Take);

public enum AdminUserSort
{
    EmailAscending = 0,

    NewestFirst = 1,

    PagesUsedDescending = 2,
}

public sealed record AdminUserPage(IReadOnlyList<AdminUserRow> Rows, int TotalCount);

public sealed record AdminUserRow(
    Guid UserId,
    string Email,
    bool EmailVerified,
    bool LockedOut,
    DateTimeOffset? LockoutEndsAtUtc,
    IReadOnlyList<string> Roles,
    DateTimeOffset? CreatedAtUtc,
    int PagesUsed,
    int EffectiveCap,
    int ReceiptCount);

public sealed record AdminUserDetail(
    Guid UserId,
    string Email,
    bool EmailVerified,
    bool LockedOut,
    DateTimeOffset? LockoutEndsAtUtc,
    int FailedAccessAttempts,
    IReadOnlyList<string> Roles,
    AdminUserProfile? Profile,
    AdminUserQuota Quota,
    IReadOnlyList<AdminUserReceiptStatusCount> ReceiptsByStatus,
    int ReceiptTotal);

public sealed record AdminUserProfile(
    string DisplayName,
    string LanguageCode,
    string CurrencyCode,
    string? HomeCity,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record AdminUserQuota(
    string PeriodKey,
    int? CapOverride,
    int BonusPages,
    int PagesUsed,
    int PagesReserved,
    int EffectiveCap,
    int PagesRemaining);

public sealed record AdminUserReceiptStatusCount(ReceiptStatus Status, int Count);
