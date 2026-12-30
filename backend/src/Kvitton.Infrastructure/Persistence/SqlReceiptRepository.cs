using System.Linq.Expressions;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlReceiptRepository : IReceiptRepository
{
    private const string TransactionDateProperty =
        Configurations.ReceiptConfiguration.TransactionDateProperty;

    private const string TotalAmountProperty =
        Configurations.ReceiptConfiguration.TotalAmountProperty;

    private readonly KvittonDbContext _context;

    public SqlReceiptRepository(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public void Add(Receipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);

        _context.Receipts.Add(receipt);
    }

    internal static async Task<QueuedReceipt?> FindReanalysisCandidateAsync(
        KvittonDbContext context, CancellationToken cancellationToken)
    {
        var eligible = context.Receipts.AsNoTracking()
            .Where(r => r.Status == ReceiptStatus.NeedsReview && !r.AnalysisProtectedByUser
                && r.AnalysisRevision < ReceiptReanalysis.CurrentRevision
                && r.RequestedAnalysisRevision < ReceiptReanalysis.CurrentRevision
                && context.Set<ReceiptImage>().Any(image => image.ReceiptId == r.Id));
        var incomplete = await eligible
            .Where(r => (r.AnalysisIssues & ReceiptReanalysis.MissingCoreFields) != 0
                || EF.Property<string?>(r, Configurations.ReceiptConfiguration.MerchantNameRawProperty)!
                    .StartsWith(ReceiptReanalysis.SloganPrefix)
                || EF.Property<string?>(r, Configurations.ReceiptConfiguration.MerchantNameRawProperty)!
                    .StartsWith(ReceiptReanalysis.AlternateSloganPrefix)
                || r.Items.Any(item => item.Description.EndsWith(ReceiptReanalysis.CardPaymentSuffix)))
            .OrderBy(r => r.CreatedAtUtc).ThenBy(r => r.Id)
            .Select(r => new QueuedReceipt(r.Id, r.UserId))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (incomplete is not null)
        {
            return incomplete;
        }

        var partial = from receipt in eligible
                      join merchant in context.Merchants on receipt.MerchantId equals (MerchantId?)merchant.Id
                      where merchant.PostalCode == null && merchant.City == null && merchant.Address != null
                          && (EF.Functions.Like(merchant.Address, "[0-9][0-9][0-9]%")
                              || merchant.Address.StartsWith("SE-"))
                      orderby receipt.CreatedAtUtc, receipt.Id
                      select new { receipt.Id, receipt.UserId, merchant.Address };
        await foreach (var row in partial.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (Merchant.IsPostalLocality(row.Address))
            {
                return new QueuedReceipt(row.Id, row.UserId);
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<ReceiptId>> WithStoredImagesAsync(
        Guid userId, IReadOnlyCollection<ReceiptId> ids, CancellationToken cancellationToken = default) =>
        await _context.Receipts
            .Where(r => r.UserId == userId && ids.Contains(r.Id)
                && _context.Set<ReceiptImage>().Any(image => image.ReceiptId == r.Id))
            .Select(r => r.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Receipt?> FindAsync(
        ReceiptId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        OwnedReceipts(_context, id, userId).SingleOrDefaultAsync(cancellationToken);

    internal static IQueryable<Receipt> OwnedReceipts(
        KvittonDbContext context,
        ReceiptId id,
        Guid userId) =>
        context.Receipts
            .Include(receipt => receipt.Items.OrderBy(item => item.SortOrder))
            .Where(receipt => receipt.Id == id && receipt.UserId == userId);

    public Task<ExactDuplicateMatch?> FindDuplicateAsync(
        FileHash fileHash,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileHash);

        return DuplicatesOf(_context, fileHash, userId).FirstOrDefaultAsync(cancellationToken);
    }

    internal static IQueryable<ExactDuplicateMatch> DuplicatesOf(
        KvittonDbContext context,
        FileHash fileHash,
        Guid userId) =>
        from image in context.Set<ReceiptImage>()
        where image.FileHash == fileHash
        join receipt in context.Receipts on image.ReceiptId equals receipt.Id
        where receipt.UserId == userId
        orderby receipt.CreatedAtUtc, receipt.Id
        select new ExactDuplicateMatch(receipt.Id, receipt.Status, receipt.CreatedAtUtc);

    public async Task<IReadOnlyList<FuzzyDuplicateCandidate>> FindFuzzyDuplicatesAsync(
        FuzzyDuplicateCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        return await FuzzyDuplicatesOf(_context, criteria)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    internal static IQueryable<FuzzyDuplicateCandidate> FuzzyDuplicatesOf(
        KvittonDbContext context,
        FuzzyDuplicateCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(criteria);

        var earliest = criteria.EarliestDate;
        var latest = criteria.LatestDate;
        var lowest = criteria.LowestTotal;
        var highest = criteria.HighestTotal;
        var date = criteria.TransactionDate;
        var total = criteria.Total.Amount;

        return context.Receipts
            .Where(receipt =>
                receipt.UserId == criteria.UserId
                && receipt.Id != criteria.Excluding
                && receipt.MerchantId == criteria.MerchantId
                && (receipt.Status == ReceiptStatus.Confirmed
                    || receipt.Status == ReceiptStatus.NeedsReview)
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty) >= earliest
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty) <= latest
                && EF.Property<decimal?>(receipt, TotalAmountProperty) >= lowest
                && EF.Property<decimal?>(receipt, TotalAmountProperty) <= highest)
            .OrderBy(receipt =>
                EF.Property<DateOnly?>(receipt, TransactionDateProperty) == date ? 0 : 1)
            .ThenBy(receipt =>
                EF.Property<decimal?>(receipt, TotalAmountProperty) == total ? 0 : 1)
            .ThenBy(receipt => receipt.Id)
            .Select(receipt => new FuzzyDuplicateCandidate(
                receipt.Id,
                EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value,
                EF.Property<decimal?>(receipt, TotalAmountProperty)!.Value));
    }

    public async Task<ReceiptListPage> ListAsync(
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
        var matching = Matching(_context, userId, status, category);

        if (from is { } start && to is { } end)
        {
            matching = matching.Where(receipt =>
                EF.Property<DateOnly?>(receipt, TransactionDateProperty) >= start
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty) <= end);
        }

        if (merchant is { } wantedMerchant)
        {
            matching = matching.Where(receipt => receipt.MerchantId == wantedMerchant);
        }

        if (search is not null)
        {
            matching = Searched(_context, matching, search);
        }

        var totalCount = await matching.CountAsync(cancellationToken).ConfigureAwait(false);

        var items = await Page(matching, order, skip, take, _context.Merchants, _context.Categories)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new ReceiptListPage(items, totalCount);
    }

    internal static IQueryable<Receipt> Searched(
        KvittonDbContext context,
        IQueryable<Receipt> matching,
        ReceiptTextSearch search)
    {
        var term = search.Term;
        var min = search.MinTotal;
        var max = search.MaxTotal;

        return matching.Where(receipt =>
            EF.Property<string?>(receipt, Configurations.ReceiptConfiguration.MerchantNameRawProperty)!.Contains(term)
            || context.Merchants.Any(m => m.Id == receipt.MerchantId && m.CanonicalName.Contains(term))
            || context.Set<ReceiptItem>().Any(item => item.ReceiptId == receipt.Id && item.Description.Contains(term))
            || (min != null
                && EF.Property<decimal?>(receipt, TotalAmountProperty) >= min
                && EF.Property<decimal?>(receipt, TotalAmountProperty) < max));
    }

    internal static IQueryable<Receipt> Matching(
        KvittonDbContext context,
        Guid userId,
        ReceiptStatus? status,
        ReceiptCategoryFilter category = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matching = context.Receipts.Where(receipt => receipt.UserId == userId);

        if (status is { } wanted)
        {
            matching = matching.Where(receipt => receipt.Status == wanted);
        }

        return category.Kind switch
        {
            ReceiptCategoryFilterKind.Uncategorised =>
                matching.Where(receipt => receipt.CategoryId == null),
            ReceiptCategoryFilterKind.Specific =>
                CategorisedAs(matching, category.CategoryId!.Value),
            _ => matching,
        };
    }

    private static IQueryable<Receipt> CategorisedAs(IQueryable<Receipt> matching, CategoryId categoryId) =>
        matching.Where(receipt => receipt.CategoryId == categoryId);

    internal static IQueryable<ReceiptListItem> Page(
        IQueryable<Receipt> matching,
        ReceiptListOrder order,
        int skip,
        int take,
        IQueryable<Merchant> merchants,
        IQueryable<Category> categories)
    {
        ArgumentNullException.ThrowIfNull(matching);
        ArgumentNullException.ThrowIfNull(merchants);
        ArgumentNullException.ThrowIfNull(categories);

        var rows = from receipt in matching
                   join merchant in merchants on receipt.MerchantId equals (MerchantId?)merchant.Id into directory
                   from merchant in directory.DefaultIfEmpty()
                   join category in categories on receipt.CategoryId equals (CategoryId?)category.Id into filed
                   from category in filed.DefaultIfEmpty()
                   select new
                   {
                       receipt.Id,
                       receipt.Status,
                       receipt.WaitingReason,
                       receipt.FailureReason,
                       receipt.NextAutomaticRetryAtUtc,
                       receipt.CreatedAtUtc,
                       receipt.AnalysisRevision,
                       receipt.RequestedAnalysisRevision,
                       receipt.AnalysisProtectedByUser,
                       receipt.AnalysisIssues,
                       receipt.AnalyzedAtUtc,
                       MerchantName = EF.Property<string?>(receipt, Configurations.ReceiptConfiguration.MerchantNameRawProperty),
                       TotalAmount = EF.Property<decimal?>(receipt, Configurations.ReceiptConfiguration.TotalAmountProperty),
                       receipt.CurrencyCode,
                       MerchantAddress = merchant == null || (merchant.Address == null && merchant.PostalCode == null && merchant.City == null)
                           ? null
                           : ((merchant.Address ?? "") + " " + (merchant.PostalCode ?? "") + " " + (merchant.City ?? "")).Trim(),
                       PurchaseDate = EF.Property<DateOnly?>(receipt, Configurations.ReceiptConfiguration.TransactionDateProperty),
                       PurchaseTime = EF.Property<TimeOnly?>(receipt, Configurations.ReceiptConfiguration.TransactionTimeProperty),
                       CategoryNameSv = category == null ? null : category.NameSv,
                       CategoryNameEn = category == null ? null : category.NameEn,
                   };

        var ordered = order switch
        {
            ReceiptListOrder.OldestFirst => rows.OrderBy(r => r.CreatedAtUtc).ThenBy(r => r.Id),
            ReceiptListOrder.NewestFirst => rows.OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.Id),
            ReceiptListOrder.MerchantAscending => NullLast(rows, r => r.MerchantName == null, r => r.MerchantName, false).ThenBy(r => r.Id),
            ReceiptListOrder.MerchantDescending => NullLast(rows, r => r.MerchantName == null, r => r.MerchantName, true).ThenBy(r => r.Id),
            ReceiptListOrder.AmountAscending => NullLast(rows, r => r.TotalAmount == null, r => r.TotalAmount, false).ThenBy(r => r.Id),
            ReceiptListOrder.AmountDescending => NullLast(rows, r => r.TotalAmount == null, r => r.TotalAmount, true).ThenBy(r => r.Id),
            ReceiptListOrder.CurrencyAscending => NullLast(rows, r => r.CurrencyCode == null, r => r.CurrencyCode, false).ThenBy(r => r.Id),
            ReceiptListOrder.CurrencyDescending => NullLast(rows, r => r.CurrencyCode == null, r => r.CurrencyCode, true).ThenBy(r => r.Id),
            ReceiptListOrder.AddressAscending => NullLast(rows, r => r.MerchantAddress == null, r => r.MerchantAddress, false).ThenBy(r => r.Id),
            ReceiptListOrder.AddressDescending => NullLast(rows, r => r.MerchantAddress == null, r => r.MerchantAddress, true).ThenBy(r => r.Id),
            ReceiptListOrder.PurchaseDateAscending => NullLast(rows, r => r.PurchaseDate == null, r => r.PurchaseDate, false)
                .ThenBy(r => r.PurchaseTime == null).ThenBy(r => r.PurchaseTime).ThenBy(r => r.Id),
            ReceiptListOrder.PurchaseDateDescending => NullLast(rows, r => r.PurchaseDate == null, r => r.PurchaseDate, true)
                .ThenBy(r => r.PurchaseTime == null).ThenByDescending(r => r.PurchaseTime).ThenBy(r => r.Id),
            ReceiptListOrder.StatusAscending => rows.OrderBy(r => r.Status).ThenBy(r => r.Id),
            ReceiptListOrder.StatusDescending => rows.OrderByDescending(r => r.Status).ThenBy(r => r.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(order)),
        };

        return ordered.Skip(skip).Take(take).Select(r => new ReceiptListItem(
            r.Id, r.Status, r.WaitingReason, r.FailureReason, r.NextAutomaticRetryAtUtc,
            r.CreatedAtUtc, r.MerchantName, r.TotalAmount, r.CurrencyCode,
            r.MerchantAddress, r.PurchaseDate, r.PurchaseTime,
            new ReceiptReanalysis(r.Status, r.AnalysisRevision, r.RequestedAnalysisRevision,
                r.AnalysisProtectedByUser, r.AnalysisIssues, r.AnalyzedAtUtc),
            r.CategoryNameSv, r.CategoryNameEn));
    }

    private static IOrderedQueryable<T> NullLast<T, TKey>(
        IQueryable<T> rows, Expression<Func<T, bool>> missing, Expression<Func<T, TKey>> key, bool descending)
    {
        var ordered = rows.OrderBy(missing);
        return descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key);
    }

    public Task<int> CountAsync(
        Guid userId,
        ReceiptStatus status,
        CancellationToken cancellationToken = default) =>
        Matching(_context, userId, status).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<Receipt>> FindWithLocationAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await WithLocation(_context, userId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    internal static IQueryable<Receipt> WithLocation(KvittonDbContext context, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .Where(receipt =>
                receipt.UserId == userId
                && (receipt.Latitude != null
                    || receipt.Longitude != null
                    || receipt.LocationSource != null
                    || receipt.LocationCapturedAtUtc != null));
    }

    public Task<QueuedReceipt?> FindNextQueuedAsync(CancellationToken cancellationToken = default) =>
        NextQueued(_context).FirstOrDefaultAsync(cancellationToken);

    internal static IQueryable<QueuedReceipt> NextQueued(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .Where(receipt => receipt.Status == ReceiptStatus.Queued)
            .OrderBy(receipt => receipt.CreatedAtUtc)
            .ThenBy(receipt => receipt.Id)
            .Select(receipt => new QueuedReceipt(receipt.Id, receipt.UserId));
    }

    public async Task<IReadOnlyList<Receipt>> FindQueuedAsync(
        int limit,
        CancellationToken cancellationToken = default) =>
        await Queued(_context, limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    internal static IQueryable<Receipt> Queued(KvittonDbContext context, int limit)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        return context.Receipts
            .Where(receipt => receipt.Status == ReceiptStatus.Queued)
            .OrderBy(receipt => receipt.CreatedAtUtc)
            .ThenBy(receipt => receipt.Id)
            .Take(limit);
    }

    public async Task<IReadOnlyList<Receipt>> FindRequeueableAsync(
        IReadOnlyCollection<ReceiptWaitingReason> reasonsDueNow,
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken = default) =>
        await Requeueable(_context, reasonsDueNow, dueAtUtc, limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    internal static IQueryable<Receipt> Requeueable(
        KvittonDbContext context,
        IReadOnlyCollection<ReceiptWaitingReason> reasonsDueNow,
        DateTimeOffset dueAtUtc,
        int limit)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reasonsDueNow);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        var reasons = reasonsDueNow as ReceiptWaitingReason[] ?? [.. reasonsDueNow];

        return context.Receipts
            .Where(receipt => receipt.Status == ReceiptStatus.WaitingForQuota)
            .Where(receipt =>
                (receipt.WaitingReason != null && reasons.Contains(receipt.WaitingReason.Value))
                || receipt.NextAutomaticRetryAtUtc == null
                || receipt.NextAutomaticRetryAtUtc <= dueAtUtc)
            .OrderBy(receipt => receipt.WaitingSinceUtc)
            .ThenBy(receipt => receipt.Id)
            .Take(limit);
    }

    public async Task<IReadOnlyList<Receipt>> FindStuckProcessingAsync(
        DateTimeOffset claimedBeforeUtc,
        int limit,
        CancellationToken cancellationToken = default) =>
        await StuckProcessing(_context, claimedBeforeUtc, limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    internal static IQueryable<Receipt> StuckProcessing(
        KvittonDbContext context,
        DateTimeOffset claimedBeforeUtc,
        int limit)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        return context.Receipts
            .Where(receipt => receipt.Status == ReceiptStatus.Processing)
            .Where(receipt =>
                receipt.LastProcessingAttemptAtUtc == null
                || receipt.LastProcessingAttemptAtUtc < claimedBeforeUtc)
            .OrderBy(receipt => receipt.LastProcessingAttemptAtUtc)
            .ThenBy(receipt => receipt.Id)
            .Take(limit);
    }
}
