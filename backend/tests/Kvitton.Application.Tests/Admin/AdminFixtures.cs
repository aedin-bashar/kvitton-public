using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Identity;
using Kvitton.Application.Privacy;
using Kvitton.Application.Quotas;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Tests.Admin;

internal sealed class FakeAdminDashboardReadModel : IAdminDashboardReadModel
{
    public AdminDashboardCriteria? LastRead { get; private set; }

    public AdminDashboardData Data { get; set; } = new(
        new AdminUserCounts(0, 0, 0, 0),
        [],
        new AdminQuotaGauge(500, 0, 0, ProviderReportedExhausted: false, UsersWithUsage: 0, UsersAtCap: 0),
        [],
        new AdminDataQuality(0, 0, 0));

    public Task<AdminDashboardData> ReadAsync(
        AdminDashboardCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        LastRead = criteria;

        return Task.FromResult(Data);
    }
}

internal sealed class FakeAdminUserReadModel : IAdminUserReadModel
{
    public AdminUserListCriteria? LastList { get; private set; }

    public Guid? LastDetailId { get; private set; }

    public string? LastDetailPeriodKey { get; private set; }

    public DateTimeOffset? LastDetailNowUtc { get; private set; }

    public AdminUserPage Page { get; set; } = new([], 0);

    public Dictionary<Guid, AdminUserDetail> Details { get; } = [];

    public Dictionary<Guid, AdminUserQuota> Quotas { get; } = [];

    public Guid? LastQuotaId { get; private set; }

    public string? LastQuotaPeriodKey { get; private set; }

    public int QuotaReadCount { get; private set; }

    public Task<AdminUserPage> ListAsync(
        AdminUserListCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        LastList = criteria;

        return Task.FromResult(Page);
    }

    public Task<AdminUserDetail?> FindAsync(
        Guid userId,
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        LastDetailId = userId;
        LastDetailPeriodKey = periodKey;
        LastDetailNowUtc = nowUtc;

        return Task.FromResult(Details.GetValueOrDefault(userId));
    }

    public Task<AdminUserQuota?> FindQuotaAsync(
        Guid userId,
        string periodKey,
        CancellationToken cancellationToken = default)
    {
        LastQuotaId = userId;
        LastQuotaPeriodKey = periodKey;
        QuotaReadCount++;

        if (Quotas.TryGetValue(userId, out var quota))
        {
            return Task.FromResult<AdminUserQuota?>(quota);
        }

        return Task.FromResult(Details.TryGetValue(userId, out var detail) ? detail.Quota : null);
    }
}

internal sealed class FakeAdminQuotaReadModel : IAdminQuotaReadModel
{
    public AdminQuotaReadCriteria? LastRead { get; private set; }

    public AdminQuotaData Data { get; set; } = new(
        new AdminQuotaGauge(500, 0, 0, ProviderReportedExhausted: false, UsersWithUsage: 0, UsersAtCap: 0),
        [],
        []);

    public Task<AdminQuotaData> ReadAsync(
        AdminQuotaReadCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        LastRead = criteria;

        return Task.FromResult(Data);
    }
}

internal sealed class FakeAdminAuditReadModel : IAdminAuditReadModel
{
    public AdminAuditListCriteria? LastList { get; private set; }

    public AdminAuditPage Page { get; set; } = new([], 0);

    public Task<AdminAuditPage> ListAsync(
        AdminAuditListCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        LastList = criteria;

        return Task.FromResult(Page);
    }
}

internal sealed class FakeUserQuotaUsageStore : IUserQuotaUsageStore
{
    private readonly Dictionary<(Guid UserId, string PeriodKey), UserQuotaUsage> _rows = [];

    public List<(Guid UserId, string PeriodKey, DateTimeOffset NowUtc)> Calls { get; } = [];

    public void Seed(UserQuotaUsage usage) => _rows[(usage.UserId, usage.PeriodKey)] = usage;

    public Task<UserQuotaUsage> FindOrOpenAsync(
        Guid userId,
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        Calls.Add((userId, periodKey, nowUtc));

        var key = (userId, periodKey);

        if (!_rows.TryGetValue(key, out var usage))
        {
            usage = UserQuotaUsage.Open(Guid.NewGuid(), userId, periodKey, nowUtc);
            _rows[key] = usage;
        }

        return Task.FromResult(usage);
    }
}

internal sealed class FakeAdminReceiptReadModel : IAdminReceiptReadModel
{
    public AdminReceiptListCriteria? LastList { get; private set; }

    public AdminReceiptPage Page { get; set; } = new([], 0);

    public Task<AdminReceiptPage> ListAsync(
        AdminReceiptListCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        LastList = criteria;

        return Task.FromResult(Page);
    }
}

internal sealed class FakeAdminProcessingAttemptReadModel : IAdminProcessingAttemptReadModel
{
    public AdminProcessingAttemptCriteria? LastList { get; private set; }

    public AdminProcessingAttemptPage Page { get; set; } = new([], 0, []);

    public Task<AdminProcessingAttemptPage> ListAsync(
        AdminProcessingAttemptCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        LastList = criteria;

        return Task.FromResult(Page);
    }
}

internal sealed class FakeAdminReceiptStore : IAdminReceiptStore
{
    private readonly Dictionary<Guid, Receipt> _receipts = [];

    public List<Guid> Reads { get; } = [];

    public Receipt Seed(Receipt receipt)
    {
        _receipts[receipt.Id.Value] = receipt;

        return receipt;
    }

    public Task<Receipt?> FindAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default)
    {
        Reads.Add(receiptId.Value);

        return Task.FromResult(_receipts.GetValueOrDefault(receiptId.Value));
    }
}

internal sealed class FakeAuditLog : IAuditLog
{
    public List<NewAuditLogEntry> Entries { get; } = [];

    public void Add(NewAuditLogEntry entry) => Entries.Add(entry);
}

internal sealed class FakeAdminMerchantReadModel : IAdminMerchantReadModel
{
    public AdminMerchantListCriteria? LastList { get; private set; }

    public AdminMerchantPage Page { get; set; } = new([], 0);

    public Task<AdminMerchantPage> ListAsync(
        AdminMerchantListCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        LastList = criteria;

        return Task.FromResult(Page);
    }
}

internal sealed class FakeAdminMerchantStore : IAdminMerchantStore
{
    private readonly Dictionary<Guid, Merchant> _merchants = [];

    public List<Guid> Reads { get; } = [];

    public List<(Guid Survivor, Guid Duplicate)> Merges { get; } = [];

    public MerchantMergeCounts MergeResult { get; set; } = new(0, 0);

    public bool ThrowOnMerge { get; set; }

    public Merchant Seed(Merchant merchant)
    {
        _merchants[merchant.Id.Value] = merchant;

        return merchant;
    }

    public Task<Merchant?> FindAsync(
        MerchantId merchantId,
        CancellationToken cancellationToken = default)
    {
        Reads.Add(merchantId.Value);

        return Task.FromResult(_merchants.GetValueOrDefault(merchantId.Value));
    }

    public Task<MerchantMergeCounts> MergeAsync(
        Merchant survivor,
        Merchant duplicate,
        CancellationToken cancellationToken = default)
    {
        if (ThrowOnMerge)
        {
            throw new InvalidOperationException("merge blew up");
        }

        Merges.Add((survivor.Id.Value, duplicate.Id.Value));

        return Task.FromResult(MergeResult);
    }
}

internal sealed class FakeAdminCategoryReadModel : IAdminCategoryReadModel
{
    public IReadOnlyList<Category> Categories { get; set; } = [];

    public Task<IReadOnlyList<Category>> ListSystemAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Categories);
}

internal sealed class FakeAdminCategoryStore : IAdminCategoryStore
{
    private readonly Dictionary<Guid, Category> _categories = [];

    public List<Guid> Reads { get; } = [];

    public Category Seed(Category category)
    {
        _categories[category.Id.Value] = category;

        return category;
    }

    public Task<Category?> FindAsync(CategoryId categoryId, CancellationToken cancellationToken = default)
    {
        Reads.Add(categoryId.Value);

        return Task.FromResult(_categories.GetValueOrDefault(categoryId.Value));
    }
}

internal sealed class FakeAdminCategoryRuleReadModel : IAdminCategoryRuleReadModel
{
    public AdminCategoryRuleListCriteria? LastList { get; private set; }

    public AdminCategoryRulePage Page { get; set; } = new([], 0);

    public Task<AdminCategoryRulePage> ListAsync(
        AdminCategoryRuleListCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        LastList = criteria;

        return Task.FromResult(Page);
    }
}

internal sealed class FakeAdminCategoryRuleStore : IAdminCategoryRuleStore
{
    private readonly Dictionary<Guid, CategoryRule> _rules = [];

    public List<Guid> Reads { get; } = [];

    public List<CategoryRule> Added { get; } = [];

    public List<CategoryRule> Removed { get; } = [];

    public CategoryRule Seed(CategoryRule rule)
    {
        _rules[rule.Id.Value] = rule;

        return rule;
    }

    public Task<CategoryRule?> FindSystemAsync(
        CategoryRuleId ruleId,
        CancellationToken cancellationToken = default)
    {
        Reads.Add(ruleId.Value);

        var rule = _rules.GetValueOrDefault(ruleId.Value);

        return Task.FromResult(rule?.Scope is CategoryRuleScope.System ? rule : null);
    }

    public void Add(CategoryRule rule)
    {
        Added.Add(rule);
        _rules[rule.Id.Value] = rule;
    }

    public void Remove(CategoryRule rule) => Removed.Add(rule);
}

internal sealed class FakeAdminIdentityService : IIdentityService
{
    public HashSet<Guid> Accounts { get; } = [];

    public Dictionary<Guid, List<string>> Roles { get; } = [];

    public Dictionary<Guid, DateTimeOffset?> Lockouts { get; } = [];

    public List<(Guid UserId, IReadOnlyList<string> Roles)> RoleSetCalls { get; } = [];

    public RoleChangeResult? RoleOutcomeOverride { get; set; }

    public Guid With(params string[] roles)
    {
        var id = Guid.NewGuid();

        Accounts.Add(id);
        Roles[id] = [.. roles];

        return id;
    }

    public Task<bool> SetLockoutAsync(
        Guid userId,
        DateTimeOffset? lockoutEndUtc,
        CancellationToken cancellationToken = default)
    {
        if (!Accounts.Contains(userId))
        {
            return Task.FromResult(false);
        }

        Lockouts[userId] = lockoutEndUtc;

        return Task.FromResult(true);
    }

    public Task<RoleChangeResult> SetRolesAsync(
        Guid userId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default)
    {
        RoleSetCalls.Add((userId, roles));

        if (RoleOutcomeOverride is { } forced)
        {
            return Task.FromResult(forced);
        }

        if (!Accounts.Contains(userId))
        {
            return Task.FromResult(RoleChangeResult.UserNotFound());
        }

        Roles[userId] = [.. roles];

        return Task.FromResult(RoleChangeResult.Success());
    }

    public Task<RegistrationResult> RegisterAsync(string email, string password, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PasswordSignInResult> CheckPasswordAsync(string email, string password, LoginContext login, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<EmailConfirmationResult> ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task PasswordChangedAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<PasswordResetResult> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<AccountSummary?> GetAccountAsync(Guid userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<RoleChangeResult> AddToRoleAsync(Guid userId, string role, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<RoleChangeResult> RemoveFromRoleAsync(Guid userId, string role, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

internal sealed class FakeSessionRevoker : IRefreshTokenService
{
    public Task<bool> IsActiveAsync(Guid userId, Guid sessionKey, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public List<Guid> RevokedAllFor { get; } = [];

    public int RevokeCount { get; set; }

    public Task<int> RevokeAllSessionsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RevokedAllFor.Add(userId);

        return Task.FromResult(RevokeCount);
    }

    public Task<IssuedRefreshToken> IssueAsync(Guid userId, bool isPersistent, string createdByIp, string? deviceLabel, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<RefreshTokenRotationResult> RotateAsync(string presentedToken, string callerIp, string? deviceLabel, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<RefreshTokenSession>> GetSessionsAsync(Guid userId, string? presentedToken, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<SessionRevocationResult> RevokeSessionAsync(Guid userId, Guid sessionId, string? presentedToken, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<SessionRevocationResult> RevokeSessionByTokenAsync(string presentedToken, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<int> RevokeOtherSessionsAsync(Guid userId, string? presentedToken, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

internal sealed class FakeAdminAccountEraser : IAccountEraser
{
    public AccountErasureOutcome Outcome { get; set; } = new("erased@kvitton.test", 4, 3);

    public bool AccountGone { get; set; }

    public List<Guid> Erased { get; } = [];

    public Task<AccountErasureOutcome?> EraseAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        Erased.Add(userId);

        return Task.FromResult(AccountGone ? null : Outcome);
    }
}

internal sealed class FakeAdminHealthReadModel : IAdminHealthReadModel
{
    public int ReadCount { get; private set; }

    public AdminHealthData Data { get; set; } = new(
        new AdminHealthDatabase(0, 0, []),
        new AdminHealthMigrations(IsCurrent: true, LatestAppliedMigration: null, PendingMigrations: []),
        new AdminHealthAnalysisProvider("Fake", AzureEndpointConfigured: false, AzureApiKeyConfigured: false));

    public Task<AdminHealthData> ReadAsync(CancellationToken cancellationToken = default)
    {
        ReadCount++;

        return Task.FromResult(Data);
    }
}

internal sealed class FakeAdminSettingsStore : IAdminSettingsStore
{
    public int ReadCount { get; private set; }

    public List<(AdminSettings Settings, Guid UpdatedByUserId, DateTimeOffset UpdatedAtUtc)> Staged { get; } = [];

    public AdminSettings Settings { get; set; } = new(SignupOpen: true, DefaultUserMonthlyPages: 25, MaintenanceBannerText: string.Empty);

    public Task<AdminSettings> ReadAsync(CancellationToken cancellationToken = default)
    {
        ReadCount++;

        return Task.FromResult(Settings);
    }

    public Task StageAsync(
        AdminSettings settings,
        Guid updatedByUserId,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default)
    {
        Staged.Add((settings, updatedByUserId, updatedAtUtc));
        Settings = settings;

        return Task.CompletedTask;
    }
}

internal sealed class FakeWorkerHeartbeatRegistry : IWorkerHeartbeatRegistry
{
    private readonly Dictionary<string, WorkerHeartbeat> _beats = new(StringComparer.Ordinal);
    private readonly DateTimeOffset _now;

    public FakeWorkerHeartbeatRegistry(DateTimeOffset now)
    {
        _now = now;
        StartedAtUtc = now;
    }

    public DateTimeOffset StartedAtUtc { get; private set; }

    public void Record(string worker, bool succeeded) =>
        _beats[worker] = new WorkerHeartbeat(worker, _now, succeeded);

    public IReadOnlyList<WorkerHeartbeat> Snapshot() => [.. _beats.Values];

    public void Set(string worker, DateTimeOffset at, bool succeeded) =>
        _beats[worker] = new WorkerHeartbeat(worker, at, succeeded);

    public void SetStart(DateTimeOffset start) => StartedAtUtc = start;
}
