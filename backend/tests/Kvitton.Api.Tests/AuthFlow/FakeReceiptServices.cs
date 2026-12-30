using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Budgets;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Email;
using Kvitton.Application.Export;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Application.Returns;
using Kvitton.Application.Search;
using Kvitton.Application.Warranties;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;

namespace Kvitton.Api.Tests.AuthFlow;

internal sealed class FakeReceiptRepository : IReceiptRepository
{
    private static readonly ReceiptListPage NothingAtAll = new([], 0);

    public List<Receipt> Added { get; } = [];

    public Guid? Owner { get; set; }

    public void Add(Receipt receipt) => Added.Add(receipt);

    public bool HasImage { get; set; } = true;

    public Task<IReadOnlyList<ReceiptId>> WithStoredImagesAsync(
        Guid userId, IReadOnlyCollection<ReceiptId> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ReceiptId>>(HasImage ? [.. ids] : []);

    public Task<Receipt?> FindAsync(
        ReceiptId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Added.SingleOrDefault(
            receipt => receipt.Id == id && receipt.UserId == userId));

    public ExactDuplicateMatch? Duplicate { get; set; }

    public (FileHash Hash, Guid UserId)? LastDuplicateLookup { get; private set; }

    public Task<ExactDuplicateMatch?> FindDuplicateAsync(
        FileHash fileHash,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        LastDuplicateLookup = (fileHash, userId);

        return Task.FromResult(Holds(userId) ? Duplicate : null);
    }

    public Task<IReadOnlyList<FuzzyDuplicateCandidate>> FindFuzzyDuplicatesAsync(
        FuzzyDuplicateCriteria criteria,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FuzzyDuplicateCandidate>>([]);

    public ReceiptListPage Page { get; set; } = new([], 0);

    public MerchantId? LastListMerchant { get; private set; }

    public ReceiptTextSearch? LastListSearch { get; private set; }

    public (Guid UserId, ReceiptStatus? Status, ReceiptCategoryFilter Category, ReceiptListOrder Order, int Skip, int Take)? LastList
    {
        get;
        private set;
    }

    public Task<ReceiptListPage> ListAsync(
        Guid userId,
        ReceiptStatus? status,
        ReceiptCategoryFilter category,
        ReceiptListOrder order,
        int skip,
        int take,
        CancellationToken cancellationToken = default,
        MerchantId? merchant = null,
        ReceiptTextSearch? search = null,
        DateOnly? from = null,
        DateOnly? to = null)
    {
        LastList = (userId, status, category, order, skip, take);
        LastListMerchant = merchant;
        LastListSearch = search;

        return Task.FromResult(Holds(userId) ? Page : NothingAtAll);
    }

    public int WaitingCount { get; set; }

    public (Guid UserId, ReceiptStatus Status)? LastCount { get; private set; }

    public Task<int> CountAsync(
        Guid userId,
        ReceiptStatus status,
        CancellationToken cancellationToken = default)
    {
        LastCount = (userId, status);

        return Task.FromResult(Holds(userId) ? WaitingCount : 0);
    }

    public Guid? LastWithLocation { get; private set; }

    public Task<IReadOnlyList<Receipt>> FindWithLocationAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        LastWithLocation = userId;

        IReadOnlyList<Receipt> withLocation =
        [
            .. Added.Where(receipt =>
                receipt.UserId == userId
                && (receipt.Latitude is not null
                    || receipt.Longitude is not null
                    || receipt.LocationSource is not null
                    || receipt.LocationCapturedAtUtc is not null)),
        ];

        return Task.FromResult(withLocation);
    }

    public Task<QueuedReceipt?> FindNextQueuedAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<QueuedReceipt?>(null);

    public Task<IReadOnlyList<Receipt>> FindQueuedAsync(
        int limit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Receipt>>([]);

    public Task<IReadOnlyList<Receipt>> FindRequeueableAsync(
        IReadOnlyCollection<ReceiptWaitingReason> reasonsDueNow,
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Receipt>>([]);

    public Task<IReadOnlyList<Receipt>> FindStuckProcessingAsync(
        DateTimeOffset claimedBeforeUtc,
        int limit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Receipt>>([]);

    private bool Holds(Guid userId) => Owner is not { } owner || owner == userId;
}

internal sealed class FakeReceiptImageStore : IReceiptImageStore
{
    public List<NewReceiptImage> Added { get; } = [];

    public void Add(NewReceiptImage image) => Added.Add(image);

    public StoredBytes? Image { get; set; }

    public StoredBytes? Thumbnail { get; set; }

    public Guid? Owner { get; set; }

    public List<(ReceiptId ReceiptId, Guid UserId, bool Thumbnail)> Reads { get; } = [];

    public DisposalTrackingStream? LastStream { get; private set; }

    public Task<ReceiptImageContent?> OpenAsync(
        ReceiptId receiptId,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Serve(receiptId, userId, thumbnail: false, Image));

    public Task<ReceiptImageContent?> OpenThumbnailAsync(
        ReceiptId receiptId,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Serve(receiptId, userId, thumbnail: true, Thumbnail));

    private ReceiptImageContent? Serve(
        ReceiptId receiptId,
        Guid userId,
        bool thumbnail,
        StoredBytes? stored)
    {
        Reads.Add((receiptId, userId, thumbnail));

        if (stored is null || (Owner is { } owner && owner != userId))
        {
            return null;
        }

        LastStream = new DisposalTrackingStream(stored.Content);

        return new ReceiptImageContent(
            LastStream,
            stored.ContentType,
            stored.Content.Length,
            stored.FileHash);
    }
}

internal sealed record StoredBytes(byte[] Content, string ContentType, FileHash FileHash);

internal sealed class DisposalTrackingStream : MemoryStream
{
    public DisposalTrackingStream(byte[] buffer)
        : base(buffer, writable: false)
    {
    }

    public bool Disposed { get; private set; }

    protected override void Dispose(bool disposing)
    {
        Disposed = true;

        base.Dispose(disposing);
    }
}

internal sealed class FakeReceiptDuplicateFlagStore : IReceiptDuplicateFlagStore
{
    public List<NewDuplicateFlag> Added { get; } = [];

    public int Resolutions { get; private set; }

    public void Add(NewDuplicateFlag flag) => Added.Add(flag);

    public Task<IReadOnlyList<ReceiptId>> ListMatchedAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ReceiptId> matched =
        [
            .. Added
                .Where(flag => flag.ReceiptId == receiptId)
                .Select(flag => flag.MatchedReceiptId),
        ];

        return Task.FromResult(matched);
    }

    public Task<IReadOnlyList<DuplicateFlag>> ListAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DuplicateFlag> flags =
        [
            .. Added
                .Where(flag => flag.ReceiptId == receiptId)
                .OrderByDescending(flag => flag.Score)
                .ThenByDescending(flag => flag.DetectedAtUtc)
                .Select(flag => new DuplicateFlag(
                    flag.MatchedReceiptId,
                    flag.Kind,
                    flag.Score,
                    flag.DetectedAtUtc,
                    flag.Resolution,
                    flag.ResolvedAtUtc)),
        ];

        return Task.FromResult(flags);
    }

    public Task<DuplicateFlagOutcome> ResolveAsync(
        ReceiptId receiptId,
        ReceiptId matchedReceiptId,
        DuplicateResolution resolution,
        DateTimeOffset resolvedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var index = Added.FindIndex(flag =>
            flag.ReceiptId == receiptId && flag.MatchedReceiptId == matchedReceiptId);

        if (index < 0)
        {
            return Task.FromResult(DuplicateFlagOutcome.NotFlagged);
        }

        if (Added[index].Resolution is not DuplicateResolution.Pending)
        {
            return Task.FromResult(DuplicateFlagOutcome.AlreadyResolved);
        }

        Added[index] = Added[index] with
        {
            Resolution = resolution,
            ResolvedAtUtc = resolvedAtUtc,
        };

        Resolutions++;

        return Task.FromResult(DuplicateFlagOutcome.Resolved);
    }
}

internal sealed class FakeMerchantRepository : IMerchantRepository
{
    public List<Merchant> Added { get; } = [];

    public Merchant Existing(string name, DateTimeOffset createdAtUtc)
    {
        var merchant = Merchant.FirstSeen(MerchantName.From(name), createdAtUtc);

        Added.Add(merchant);

        return merchant;
    }

    public Task<Merchant?> FindByKeyAsync(
        string normalisedKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(normalisedKey);

        var merchant = Added.FirstOrDefault(
            candidate => string.Equals(
                candidate.NormalisedKey,
                normalisedKey,
                StringComparison.Ordinal));

        return Task.FromResult(merchant);
    }

    public Task<IReadOnlyList<Merchant>> ListByIdsAsync(
        IReadOnlyCollection<MerchantId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        IReadOnlyList<Merchant> found = [.. Added.Where(merchant => ids.Contains(merchant.Id))];

        return Task.FromResult(found);
    }

    public void Add(Merchant merchant)
    {
        ArgumentNullException.ThrowIfNull(merchant);

        Added.Add(merchant);
    }

    public Task<IReadOnlyList<Merchant>> FindPendingGeocodingAsync(
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);

        IReadOnlyList<Merchant> pending = Added
            .Where(merchant =>
                merchant.GeocodeStatus is MerchantGeocodeStatus.NotAttempted
                    or MerchantGeocodeStatus.Failed)
            .Where(merchant =>
                merchant.Address is not null
                || merchant.PostalCode is not null
                || merchant.City is not null)
            .OrderBy(merchant => merchant.CreatedAtUtc)
            .Take(batchSize)
            .ToList();

        return Task.FromResult(pending);
    }
}

internal sealed class FakeCategoryRepository : ICategoryRepository
{
    public List<Category> Categories { get; } = [];

    public Task<Category?> FindAsync(CategoryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Categories.Find(category => category.Id == id));

    public Task<Category?> FindOwnedAsync(
        CategoryId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Categories.Find(category =>
            category.Id == id && !category.IsSystem && category.UserId == userId));

    public Task<IReadOnlyList<Category>> ListForAsync(
        Guid userId,
        bool includeRetired = false,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Category> visible =
        [
            .. Categories
                .Where(category => includeRetired || category.IsActive)
                .Where(category => category.IsSystem || category.UserId == userId)
                .OrderBy(category => category.SortOrder)
                .ThenBy(category => category.NameSv, StringComparer.Ordinal),
        ];

        return Task.FromResult(visible);
    }

    public void Add(Category category) => Categories.Add(category);
}

internal sealed class FakeCategoryRuleRepository : ICategoryRuleRepository
{
    public List<CategoryRule> Rules { get; } = [];

    public List<CategoryRule> Removed { get; } = [];

    public Task<IReadOnlyList<CategoryRule>> FindUserRulesAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CategoryRule>>(
            [.. Rules.Where(rule => rule.Scope == CategoryRuleScope.User && rule.UserId == userId)]);

    public Task<IReadOnlyList<CategoryRule>> FindSystemRulesAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CategoryRule>>(
            [.. Rules.Where(rule => rule.Scope == CategoryRuleScope.System)]);

    public Task<CategoryRule?> FindUserRuleAsync(
        Guid userId,
        string normalisedMerchantKey,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Rules.FirstOrDefault(rule =>
            rule.Scope == CategoryRuleScope.User
            && rule.UserId == userId
            && rule.MatchType == CategoryRuleMatchType.MerchantExact
            && rule.Pattern == normalisedMerchantKey));

    public void Add(CategoryRule rule) => Rules.Add(rule);

    public Task<CategoryRule?> FindOwnedAsync(
        CategoryRuleId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Rules.FirstOrDefault(rule =>
            rule.Id == id && rule.Scope == CategoryRuleScope.User && rule.UserId == userId));

    public void Remove(CategoryRule rule)
    {
        Rules.Remove(rule);
        Removed.Add(rule);
    }
}

internal sealed class FakeCategoryRuleReadModel : ICategoryRuleReadModel
{
    public Dictionary<Guid, List<LearnedRuleRow>> Rows { get; } = [];

    public List<Guid> Reads { get; } = [];

    public Task<IReadOnlyList<LearnedRuleRow>> ListLearnedAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        Reads.Add(userId);

        return Task.FromResult<IReadOnlyList<LearnedRuleRow>>(
            Rows.TryGetValue(userId, out var rows) ? [.. rows] : []);
    }
}

internal sealed class FakeMerchantInsightsReadModel : IMerchantInsightsReadModel
{
    public (DateOnly? From, DateOnly? To)? LastBounds { get; private set; }

    public Dictionary<Guid, MerchantSpendingSnapshot> Snapshots { get; } = [];

    public (Guid UserId, MerchantId MerchantId, int UsualItemLimit)? LastRead { get; private set; }

    public Task<MerchantSpendingSnapshot?> FindAsync(
        Guid userId,
        MerchantId merchantId,
        int usualItemLimit,
        CancellationToken cancellationToken = default,
        DateOnly? from = null, DateOnly? to = null)
    {
        LastRead = (userId, merchantId, usualItemLimit);
        LastBounds = (from, to);

        return Task.FromResult(
            Snapshots.TryGetValue(merchantId.Value, out var snapshot) ? snapshot : null);
    }
}

internal sealed class FakeSpendingInsightsReadModel : ISpendingInsightsReadModel, ISpendingPeriodReader
{
    public IReadOnlyList<SpendingReceiptRow> Rows { get; set; } = [];

    public DateOnly? EarliestDate { get; set; }

    public (Guid UserId, DateOnly From, DateOnly To)? LastRead { get; private set; }

    public Guid? LastEarliestRead { get; private set; }

    public IReadOnlyList<MerchantFirstVisit>? MerchantFirstVisits { get; set; }

    public Guid? LastFirstVisitsRead { get; private set; }

    public Task<IReadOnlyList<SpendingReceiptRow>> ReadAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        LastRead = (userId, from, to);

        return Task.FromResult(Rows);
    }

    public Task<SpendingPeriod?> ReadPeriodAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Rows.Count == 0
            ? null
            : new SpendingPeriod(Rows.Min(row => row.Date), Rows.Max(row => row.Date)));

    public Task<DateOnly?> ReadEarliestDateAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        LastEarliestRead = userId;

        return Task.FromResult(
            EarliestDate ?? Rows.Select(row => (DateOnly?)row.Date).Min());
    }

    public Task<IReadOnlyList<MerchantFirstVisit>> ReadMerchantFirstVisitsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        LastFirstVisitsRead = userId;

        IReadOnlyList<MerchantFirstVisit> folded = MerchantFirstVisits ??
        [
            .. Rows
                .Where(row => row.MerchantId is not null)
                .GroupBy(row => row.MerchantId!.Value)
                .Select(group => new MerchantFirstVisit(group.Key, group.Min(row => row.Date))),
        ];

        return Task.FromResult(folded);
    }
}

internal sealed class FakeItemInsightsReadModel : IItemInsightsReadModel
{
    public (DateOnly? From, DateOnly? To)? LastBounds { get; private set; }

    public IReadOnlyList<ItemLineRow> Lines { get; set; } = [];

    public IReadOnlyList<ItemPriceRow> Purchases { get; set; } = [];

    public (Guid UserId, DateOnly From, DateOnly To)? LastRead { get; private set; }

    public (Guid UserId, string NormalisedName, MerchantId? MerchantId)? LastHistoryRead
    {
        get;
        private set;
    }

    public Task<IReadOnlyList<ItemLineRow>> ReadAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        LastRead = (userId, from, to);

        return Task.FromResult(Lines);
    }

    public Task<IReadOnlyList<ItemPriceRow>> ReadPriceHistoryAsync(
        Guid userId,
        string normalisedName,
        MerchantId? merchantId,
        CancellationToken cancellationToken = default,
        DateOnly? from = null, DateOnly? to = null)
    {
        LastHistoryRead = (userId, normalisedName, merchantId);
        LastBounds = (from, to);

        return Task.FromResult(Purchases);
    }
}

internal sealed class FakeVatInsightsReadModel : IVatInsightsReadModel
{
    public IReadOnlyList<VatReceiptRow> Receipts { get; set; } = [];

    public IReadOnlyList<VatRateLineRow> Lines { get; set; } = [];

    public (Guid UserId, DateOnly From, DateOnly To, bool BusinessOnly)? LastReceiptsRead
    {
        get;
        private set;
    }

    public (Guid UserId, DateOnly From, DateOnly To, bool BusinessOnly)? LastRateLinesRead
    {
        get;
        private set;
    }

    public Task<IReadOnlyList<VatReceiptRow>> ReadReceiptsAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        bool businessOnly,
        CancellationToken cancellationToken = default)
    {
        LastReceiptsRead = (userId, from, to, businessOnly);

        return Task.FromResult(Receipts);
    }

    public Task<IReadOnlyList<VatRateLineRow>> ReadRateLinesAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        bool businessOnly,
        CancellationToken cancellationToken = default)
    {
        LastRateLinesRead = (userId, from, to, businessOnly);

        return Task.FromResult(Lines);
    }
}

internal sealed class FakePlacesInsightsReadModel : IPlacesInsightsReadModel
{
    public (DateOnly? From, DateOnly? To)? LastBounds { get; private set; }

    public IReadOnlyList<PlaceReceiptRow> Rows { get; set; } = [];

    public Guid? LastRead { get; private set; }

    public Task<IReadOnlyList<PlaceReceiptRow>> ReadAsync(
        Guid userId,
        CancellationToken cancellationToken = default,
        DateOnly? from = null, DateOnly? to = null)
    {
        LastRead = userId;
        LastBounds = (from, to);

        return Task.FromResult(Rows);
    }
}

internal sealed class FakeSearchReadModel : ISearchReadModel
{
    public IReadOnlyList<MerchantSearchRow> Merchants { get; set; } = [];

    public IReadOnlyList<ItemSearchRow> Items { get; set; } = [];

    public IReadOnlyList<ReceiptSearchRow> Receipts { get; set; } = [];

    public (Guid UserId, string Term)? LastMerchantRead { get; private set; }

    public (decimal Min, decimal Max)? LastWindow { get; private set; }

    public Task<IReadOnlyList<MerchantSearchRow>> SearchMerchantsAsync(
        Guid userId,
        string term,
        CancellationToken cancellationToken = default)
    {
        LastMerchantRead = (userId, term);

        return Task.FromResult(Merchants);
    }

    public Task<IReadOnlyList<ItemSearchRow>> SearchItemsAsync(
        Guid userId,
        string term,
        int limit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ItemSearchRow>>([.. Items.Take(limit)]);

    public Task<IReadOnlyList<ReceiptSearchRow>> SearchReceiptsByTotalAsync(
        Guid userId,
        decimal minInclusive,
        decimal maxExclusive,
        int limit,
        CancellationToken cancellationToken = default)
    {
        LastWindow = (minInclusive, maxExclusive);

        return Task.FromResult<IReadOnlyList<ReceiptSearchRow>>([.. Receipts.Take(limit)]);
    }
}

internal sealed class FakeBudgetRepository : IBudgetRepository
{
    public List<Budget> Budgets { get; } = [];

    public List<Budget> Removed { get; } = [];

    public void Add(Budget budget) => Budgets.Add(budget);

    public Task<Budget?> FindOwnedAsync(
        BudgetId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Budgets.Find(budget => budget.Id == id && budget.UserId == userId));

    public Task<IReadOnlyList<Budget>> ListForAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Budget>>(
            [.. Budgets.Where(budget => budget.UserId == userId)]);

    public void Remove(Budget budget)
    {
        Budgets.Remove(budget);
        Removed.Add(budget);
    }
}

internal sealed class FakeWarrantyRepository : IWarrantyRepository
{
    public List<WarrantyTracking> Warranties { get; } = [];

    public List<WarrantyTracking> Removed { get; } = [];

    public void Add(WarrantyTracking warranty) => Warranties.Add(warranty);

    public Task<WarrantyTracking?> FindOwnedAsync(
        WarrantyTrackingId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Warranties.Find(w => w.Id == id && w.UserId == userId));

    public Task<IReadOnlyList<WarrantyTracking>> ListForAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<WarrantyTracking>>(
        [
            .. Warranties
                .Where(w => w.UserId == userId)
                .OrderBy(w => w.ExpiresOn)
                .ThenBy(w => w.Id.Value),
        ]);

    public Task<IReadOnlyList<WarrantyTracking>> ListPendingReminderAsync(
        Guid userId,
        DateOnly asOf,
        int leadDays,
        CancellationToken cancellationToken = default)
    {
        var cutoff = asOf.AddDays(leadDays);

        return Task.FromResult<IReadOnlyList<WarrantyTracking>>(
        [
            .. Warranties
                .Where(w => w.UserId == userId
                    && w.ReminderSentAtUtc is null
                    && w.ExpiresOn >= asOf
                    && w.ExpiresOn <= cutoff)
                .OrderBy(w => w.ExpiresOn)
                .ThenBy(w => w.Id.Value),
        ]);
    }

    public void Remove(WarrantyTracking warranty)
    {
        Warranties.Remove(warranty);
        Removed.Add(warranty);
    }
}

internal sealed class FakeOpenReturnsReadModel : IOpenReturnsReadModel
{
    public IReadOnlyList<OpenReturnRow> Rows { get; set; } = [];

    public (Guid UserId, DateOnly AsOf)? LastRead { get; private set; }

    public Task<IReadOnlyList<OpenReturnRow>> ReadOpenAsync(
        Guid userId,
        DateOnly asOf,
        CancellationToken cancellationToken = default)
    {
        LastRead = (userId, asOf);

        return Task.FromResult(Rows);
    }
}

internal sealed class FakeReceiptExportReadModel : IReceiptExportReadModel
{
    public IReadOnlyList<ReceiptExportRow> Rows { get; set; } = [];

    public (Guid UserId, ReceiptStatus? Status, ReceiptCategoryFilter Category)? LastRead
    {
        get;
        private set;
    }

    public Task<IReadOnlyList<ReceiptExportRow>> ReadForExportAsync(
        Guid userId,
        ReceiptStatus? status,
        ReceiptCategoryFilter category,
        CancellationToken cancellationToken = default)
    {
        LastRead = (userId, status, category);

        return Task.FromResult(Rows);
    }
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;

        return Task.CompletedTask;
    }
}

internal sealed class FakeQuotaPeriodRenewalService : IQuotaPeriodRenewalService
{
    private readonly CalendarMonthQuotaPeriodCalculator _calendar = new();

    public List<DateTimeOffset> Checks { get; } = [];

    public QuotaPeriodRenewalOutcome Outcome { get; set; } = QuotaPeriodRenewalOutcome.AlreadyOpen;

    public Exception? Fails { get; set; }

    public Task<QuotaPeriodRenewal> EnsureCurrentPeriodAsync(
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        Checks.Add(nowUtc);

        return Fails is not null
            ? Task.FromException<QuotaPeriodRenewal>(Fails)
            : Task.FromResult(new QuotaPeriodRenewal(Outcome, _calendar.PeriodKeyAt(nowUtc)));
    }
}

internal sealed class FakeAdminUserReadModel : IAdminUserReadModel
{
    public AdminUserListCriteria? LastList { get; private set; }

    public Guid? LastDetailId { get; private set; }

    public string? LastDetailPeriodKey { get; private set; }

    public AdminUserPage Page { get; set; } = new([], 0);

    public Dictionary<Guid, AdminUserDetail> Details { get; } = [];

    public Dictionary<Guid, AdminUserQuota> Quotas { get; } = [];

    public Guid? LastQuotaId { get; private set; }

    public string? LastQuotaPeriodKey { get; private set; }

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

        return Task.FromResult(Details.GetValueOrDefault(userId));
    }

    public Task<AdminUserQuota?> FindQuotaAsync(
        Guid userId,
        string periodKey,
        CancellationToken cancellationToken = default)
    {
        LastQuotaId = userId;
        LastQuotaPeriodKey = periodKey;

        if (Quotas.TryGetValue(userId, out var quota))
        {
            return Task.FromResult<AdminUserQuota?>(quota);
        }

        return Task.FromResult(Details.TryGetValue(userId, out var detail) ? detail.Quota : null);
    }
}

internal sealed class FakeUserQuotaUsageStore : IUserQuotaUsageStore
{
    private readonly Dictionary<(Guid UserId, string PeriodKey), UserQuotaUsage> _rows = [];

    public List<(Guid UserId, string PeriodKey, DateTimeOffset NowUtc)> Calls { get; } = [];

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

internal sealed class FakeAuditLog : IAuditLog
{
    public List<NewAuditLogEntry> Entries { get; } = [];

    public void Add(NewAuditLogEntry entry) => Entries.Add(entry);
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

internal sealed class FakeEmailSender : IEmailSender
{
    public List<EmailMessage> Sent { get; } = [];

    public Exception? ThrowOn { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (ThrowOn is { } exception)
        {
            throw exception;
        }

        Sent.Add(message);

        return Task.CompletedTask;
    }
}
