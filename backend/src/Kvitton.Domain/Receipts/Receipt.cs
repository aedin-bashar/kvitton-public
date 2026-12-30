using Kvitton.Domain.Categories;
using Kvitton.Domain.Common;
using Kvitton.Domain.Merchants;

namespace Kvitton.Domain.Receipts;

public readonly record struct CategoryDecision(
    CategoryId CategoryId,
    bool FromUserRule,
    IReadOnlyList<CategoryRuleId> AppliedRuleIds);

public sealed class Receipt : AggregateRoot<ReceiptId>
{
    public const int ReturnReminderLeadDays = 7;

    public const int RetentionWindowDays = 30;

    private readonly List<ReceiptItem> _items = [];
    private readonly List<VatBreakdown> _vatBreakdown = [];

    private Receipt()
    {
    }

    private Receipt(ReceiptId id, Guid userId, DateTimeOffset uploadedAtUtc)
        : base(id)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A receipt must belong to a user.", nameof(userId));
        }

        UserId = userId;
        Status = ReceiptStatus.Uploaded;
        CreatedAtUtc = uploadedAtUtc;
        UpdatedAtUtc = uploadedAtUtc;
    }

    public Guid UserId { get; private set; }

    public ReceiptStatus Status { get; private set; }

    public ReceiptWaitingReason? WaitingReason { get; private set; }

    public ReceiptFailureReason? FailureReason { get; private set; }

    public DateTimeOffset? WaitingSinceUtc { get; private set; }

    public DateTimeOffset? NextAutomaticRetryAtUtc { get; private set; }

    public DateTimeOffset? LastProcessingAttemptAtUtc { get; private set; }

    public int ProcessingAttemptCount { get; private set; }

    public DateTimeOffset? ConfirmedAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? DeletedAtUtc { get; private set; }

    public MerchantId? MerchantId { get; private set; }

    public CategoryId? CategoryId { get; private set; }

    public const int CurrentCategoryClassificationRevision = 1;
    public bool CategoryProtectedByUser { get; private set; }
    public int CategoryClassificationRevision { get; private set; }
    public bool CanRefreshCategory => Status is ReceiptStatus.NeedsReview or ReceiptStatus.Confirmed
        && DeletedAtUtc is null && !CategoryProtectedByUser && (CategoryId is null || CategoryId == Category.FallbackId)
        && CategoryClassificationRevision < CurrentCategoryClassificationRevision;

    public decimal? Latitude { get; private set; }

    public decimal? Longitude { get; private set; }

    public ReceiptLocationSource? LocationSource { get; private set; }

    public DateTimeOffset? LocationCapturedAtUtc { get; private set; }

    public string? CurrencyCode { get; private set; }

    public ExtractedField<MerchantName>? Merchant =>
        MerchantName.TryFrom(MerchantNameRaw, out var merchant)
            ? ExtractedField<MerchantName>.Restore(
                merchant,
                MerchantNameConfidence,
                MerchantNameOriginalText,
                MerchantNameWasUserCorrected)
            : null;

    public ExtractedField<DateOnly>? TransactionDate =>
        TransactionDateValue is { } date
            ? ExtractedField<DateOnly>.Restore(
                date,
                TransactionDateConfidence,
                TransactionDateOriginalText,
                TransactionDateWasUserCorrected)
            : null;

    public ExtractedField<TimeOnly>? TransactionTime =>
        TransactionTimeValue is { } time
            ? ExtractedField<TimeOnly>.Restore(
                time,
                TransactionTimeConfidence,
                TransactionTimeOriginalText,
                TransactionTimeWasUserCorrected)
            : null;

    public ExtractedField<Money>? Subtotal =>
        Amount(SubtotalAmount, SubtotalConfidence, SubtotalOriginalText, SubtotalWasUserCorrected);

    public ExtractedField<Money>? TotalTax =>
        Amount(TaxAmount, TaxConfidence, TaxOriginalText, TaxWasUserCorrected);

    public ExtractedField<Money>? Tip =>
        Amount(TipAmount, TipConfidence, TipOriginalText, TipWasUserCorrected);

    public ExtractedField<Money>? Total =>
        Amount(TotalAmount, TotalConfidence, TotalOriginalText, TotalWasUserCorrected);

    public TotalsCheck TotalsCheck =>
        TotalsCheck.Of(Subtotal?.Value, TotalTax?.Value, Tip?.Value, Total?.Value);

    public IReadOnlyList<ReceiptItem> Items => _items;

    public IReadOnlyList<VatBreakdown> VatBreakdown => _vatBreakdown;

    public bool IsBusinessExpense { get; private set; }

    public DateOnly? ReturnDeadlineDate { get; private set; }

    public int? ReturnWindowDays { get; private set; }

    private DateOnly? ReturnDeadline() =>
        TransactionDateValue is { } date && ReturnWindowDays is { } days
            && date <= DateOnly.MaxValue.AddDays(-days)
            ? date.AddDays(days)
            : null;

    private string? MerchantNameRaw { get; set; }

    private decimal? MerchantNameConfidence { get; set; }

    private string? MerchantNameOriginalText { get; set; }

    private bool MerchantNameWasUserCorrected { get; set; }

    private DateOnly? TransactionDateValue { get; set; }

    private decimal? TransactionDateConfidence { get; set; }

    private string? TransactionDateOriginalText { get; set; }

    private bool TransactionDateWasUserCorrected { get; set; }

    private TimeOnly? TransactionTimeValue { get; set; }

    private decimal? TransactionTimeConfidence { get; set; }

    private string? TransactionTimeOriginalText { get; set; }

    private bool TransactionTimeWasUserCorrected { get; set; }

    private decimal? SubtotalAmount { get; set; }

    private decimal? SubtotalConfidence { get; set; }

    private string? SubtotalOriginalText { get; set; }

    private bool SubtotalWasUserCorrected { get; set; }

    private decimal? TaxAmount { get; set; }

    private decimal? TaxConfidence { get; set; }

    private string? TaxOriginalText { get; set; }

    private bool TaxWasUserCorrected { get; set; }

    private decimal? TipAmount { get; set; }

    private decimal? TipConfidence { get; set; }

    private string? TipOriginalText { get; set; }

    private bool TipWasUserCorrected { get; set; }

    private decimal? TotalAmount { get; set; }

    private decimal? TotalConfidence { get; set; }

    private string? TotalOriginalText { get; set; }

    private bool TotalWasUserCorrected { get; set; }

    public static Receipt Upload(ReceiptId id, Guid userId, DateTimeOffset uploadedAtUtc) =>
        new(id, userId, Normalise(uploadedAtUtc));

    public void Queue(DateTimeOffset nowUtc) =>
        Transition(nameof(Queue), ReceiptStatus.Queued, nowUtc, ReceiptStatus.Uploaded);

    public void RecordDeviceLocation(decimal latitude, decimal longitude, DateTimeOffset capturedAtUtc)
    {
        if (Status is not ReceiptStatus.Uploaded)
        {
            throw new InvalidReceiptOperationException(Id, Status, nameof(RecordDeviceLocation));
        }

        Latitude = latitude;
        Longitude = longitude;
        LocationSource = ReceiptLocationSource.DeviceGps;
        LocationCapturedAtUtc = Normalise(capturedAtUtc);
        UpdatedAtUtc = LocationCapturedAtUtc.Value;
    }

    public bool ClearLocation(DateTimeOffset nowUtc)
    {
        if (Latitude is null
            && Longitude is null
            && LocationSource is null
            && LocationCapturedAtUtc is null)
        {
            return false;
        }

        Latitude = null;
        Longitude = null;
        LocationSource = null;
        LocationCapturedAtUtc = null;
        UpdatedAtUtc = Normalise(nowUtc);

        return true;
    }

    public void Delete(DateTimeOffset nowUtc)
    {
        DeletedAtUtc = Normalise(nowUtc);
        UpdatedAtUtc = DeletedAtUtc.Value;
    }

    public void BeginProcessing(DateTimeOffset nowUtc)
    {
        var now = Transition(
            nameof(BeginProcessing),
            ReceiptStatus.Processing,
            nowUtc,
            ReceiptStatus.Queued);

        LastProcessingAttemptAtUtc = now;
        ProcessingAttemptCount++;
    }

    public void WaitForQuota(
        ReceiptWaitingReason reason,
        DateTimeOffset nowUtc,
        DateTimeOffset? nextAutomaticRetryAtUtc)
    {
        var now = Transition(
            nameof(WaitForQuota),
            ReceiptStatus.WaitingForQuota,
            nowUtc,
            ReceiptStatus.Queued,
            ReceiptStatus.Processing);

        WaitingReason = reason;
        WaitingSinceUtc ??= now;
        NextAutomaticRetryAtUtc = nextAutomaticRetryAtUtc is null
            ? null
            : Normalise(nextAutomaticRetryAtUtc.Value);
    }

    public void CompleteExtraction(DateTimeOffset nowUtc)
    {
        Transition(
            nameof(CompleteExtraction),
            ConfirmedAtUtc.HasValue && RequestedAnalysisRevision > 0
                ? ReceiptStatus.Confirmed : ReceiptStatus.NeedsReview,
            nowUtc,
            ReceiptStatus.Processing);
        ReturnDeadlineDate = ReturnDeadline();
    }

    public void Fail(ReceiptFailureReason reason, DateTimeOffset nowUtc)
    {
        Transition(nameof(Fail), ReceiptStatus.Failed, nowUtc, ReceiptStatus.Processing);

        FailureReason = reason;
    }

    public void RecoverToQueue(DateTimeOffset nowUtc) =>
        Transition(
            nameof(RecoverToQueue),
            ReceiptStatus.Queued,
            nowUtc,
            ReceiptStatus.Processing);

    public void Requeue(DateTimeOffset nowUtc) =>
        Transition(
            nameof(Requeue),
            ReceiptStatus.Queued,
            nowUtc,
            ReceiptStatus.WaitingForQuota);

    public void Confirm(DateTimeOffset nowUtc)
    {
        var now = Transition(
            nameof(Confirm),
            ReceiptStatus.Confirmed,
            nowUtc,
            ReceiptStatus.NeedsReview);

        ConfirmedAtUtc = now;
        AnalysisProtectedByUser = true;

        ReturnDeadlineDate = ReturnDeadline();
    }

    public void Reopen(DateTimeOffset nowUtc)
    {
        Transition(nameof(Reopen), ReceiptStatus.NeedsReview, nowUtc, ReceiptStatus.Confirmed);

        ConfirmedAtUtc = null;

        ReturnDeadlineDate = ReturnDeadline();
    }

    public int AnalysisRevision { get; private set; }
    public int RequestedAnalysisRevision { get; private set; }
    public bool AnalysisProtectedByUser { get; private set; }
    public bool ItemsRemovedByUser { get; private set; }
    public ReceiptAnalysisIssues AnalysisIssues { get; private set; }
    public DateTimeOffset? AnalyzedAtUtc { get; private set; }
    public bool HasSloganMerchant =>
        MerchantNameRaw?.StartsWith(ReceiptReanalysis.SloganPrefix, StringComparison.OrdinalIgnoreCase) == true
        || MerchantNameRaw?.StartsWith(ReceiptReanalysis.AlternateSloganPrefix, StringComparison.OrdinalIgnoreCase) == true;

    public bool HasPaymentItem => Items.Any(item =>
        item.Description.EndsWith(ReceiptReanalysis.CardPaymentSuffix, StringComparison.OrdinalIgnoreCase));

    public ReceiptReanalysis Reanalysis => new(Status, AnalysisRevision, RequestedAnalysisRevision,
        AnalysisProtectedByUser, AnalysisIssues
            | (HasSloganMerchant ? ReceiptAnalysisIssues.MissingMerchant : ReceiptAnalysisIssues.None)
            | (HasPaymentItem ? ReceiptAnalysisIssues.ProviderWarning : ReceiptAnalysisIssues.None), AnalyzedAtUtc);

    public bool RequestReanalysis(DateTimeOffset nowUtc, bool manual = false, Merchant? addressCandidate = null)
    {
        var eligibility = addressCandidate is not null && MerchantId == addressCandidate.Id && addressCandidate.HasPostalOnlyAddress()
            ? new ReceiptReanalysis(Status, AnalysisRevision, RequestedAnalysisRevision, AnalysisProtectedByUser,
                AnalysisIssues | ReceiptAnalysisIssues.ProviderWarning, AnalyzedAtUtc)
            : Reanalysis;
        if (!(manual ? ReceiptReanalysis.CanRequestManually(Status) : eligibility.Eligible))
        {
            return false;
        }

        Transition(nameof(RequestReanalysis), ReceiptStatus.Queued, nowUtc,
            ReceiptStatus.NeedsReview, ReceiptStatus.Confirmed, ReceiptStatus.Failed);
        RequestedAnalysisRevision = ReceiptReanalysis.CurrentRevision;
        return true;
    }

    public void RecordAnalysisMetadata(int revision, bool providerWarning, DateTimeOffset nowUtc)
    {
        if (Status != ReceiptStatus.Processing)
        {
            throw new InvalidReceiptOperationException(Id, Status, nameof(RecordAnalysisMetadata));
        }

        AnalysisRevision = Math.Max(0, revision);
        AnalyzedAtUtc = Normalise(nowUtc);
        RefreshAnalysisIssues(providerWarning);
    }

    private void RefreshAnalysisIssues(bool providerWarning)
    {
        AnalysisIssues = ReceiptAnalysisIssues.None;
        if (Merchant is null)
        {
            AnalysisIssues |= ReceiptAnalysisIssues.MissingMerchant;
        }

        if (TransactionDate is null)
        {
            AnalysisIssues |= ReceiptAnalysisIssues.MissingDate;
        }

        if (Total is null)
        {
            AnalysisIssues |= ReceiptAnalysisIssues.MissingTotal;
        }

        if (Merchant is { Confidence: < 0.90m, WasUserCorrected: false }
            || TransactionDate is { Confidence: < 0.90m, WasUserCorrected: false }
            || Total is { Confidence: < 0.90m, WasUserCorrected: false })
        {
            AnalysisIssues |= ReceiptAnalysisIssues.LowConfidence;
        }

        if (TotalsCheck.Status == TotalsCheckStatus.Inconsistent)
        {
            AnalysisIssues |= ReceiptAnalysisIssues.InconsistentTotals;
        }

        if (providerWarning)
        {
            AnalysisIssues |= ReceiptAnalysisIssues.ProviderWarning;
        }
    }

    public void Retry(DateTimeOffset nowUtc) =>
        Transition(nameof(Retry), ReceiptStatus.Queued, nowUtc, ReceiptStatus.Failed);

    public void RecordExtraction(ReceiptReading reading, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(reading);

        if (Status is not ReceiptStatus.Processing)
        {
            throw new InvalidReceiptOperationException(Id, Status, nameof(RecordExtraction));
        }

        ReturnWindowDays = reading.ReturnWindowDays is > 0 and <= 999 ? reading.ReturnWindowDays : null;

        if (RequestedAnalysisRevision > 0)
        {
            // A cleared field has no correction flag. Only refresh existing machine
            // values or complete an untouched, demonstrably partial basket.
            if (AnalysisProtectedByUser)
            {
                if (Merchant is { WasUserCorrected: false } && reading.Merchant is { } merchant)
                {
                    if (Merchant.Value != merchant.Value)
                    {
                        MerchantId = null;
                    }
                    StoreMerchant(merchant);
                }
                if (TransactionDate is { WasUserCorrected: false })
                {
                    StoreTransactionDate(reading.TransactionDate ?? TransactionDate);
                }
                if (TransactionTime is { WasUserCorrected: false })
                {
                    StoreTransactionTime(reading.TransactionTime ?? TransactionTime);
                }
                if (OneCurrency(reading) == CurrencyCode)
                {
                    if (Subtotal is { WasUserCorrected: false })
                    {
                        StoreSubtotal(reading.Subtotal ?? Subtotal);
                    }
                    if (TotalTax is { WasUserCorrected: false })
                    {
                        StoreTotalTax(reading.TotalTax ?? TotalTax);
                    }
                    if (Tip is { WasUserCorrected: false })
                    {
                        StoreTip(reading.Tip ?? Tip);
                    }
                    if (reading.HasDirectItemList && reading.Items.Count > 0 && !ItemsRemovedByUser
                        && !_items.Any(item => item.WasUserCorrected))
                    {
                        _items.Clear();
                        foreach (var (index, row) in reading.Items.Index())
                        {
                            _items.Add(ReceiptItem.Extracted(Id, row.Values, row.Confidence, index));
                        }
                    }
                    if (!reading.HasDirectItemList && Total is { WasUserCorrected: false })
                    {
                        CompleteExtractedItems(reading);
                        if (_items is [var item] && reading.Items is [var candidate]
                            && reading.Total?.Value == Total.Value && item.TotalPrice == Total.Value.Amount
                            && candidate.Values.TotalPrice == item.TotalPrice)
                        {
                            item.RefineExtractedDescription(candidate);
                        }
                    }
                    if (Total is { WasUserCorrected: false })
                    {
                        StoreTotal(reading.Total ?? Total);
                    }
                }
                UpdatedAtUtc = Normalise(nowUtc);
                return;
            }

            // A partial retry can fill a gap without erasing previously extracted core fields.
            if (reading.Total is null && Total is not null
                && OneCurrency(reading) is { } currency && currency != CurrencyCode)
            {
                return;
            }

            reading = reading with
            {
                Merchant = reading.Merchant ?? Merchant,
                TransactionDate = reading.TransactionDate ?? TransactionDate,
                TransactionTime = reading.TransactionTime ?? TransactionTime,
                Total = reading.Total ?? Total,
            };
        }

        var keepRows = RequestedAnalysisRevision > 0 && reading.Items.Count == 0
            && !HasPaymentItem && CurrencyCode == OneCurrency(reading);
        CurrencyCode = OneCurrency(reading);

        if (Merchant?.Value != reading.Merchant?.Value)
        {
            MerchantId = null;
        }

        StoreMerchant(reading.Merchant);
        StoreTransactionDate(reading.TransactionDate);
        StoreTransactionTime(reading.TransactionTime);
        StoreSubtotal(reading.Subtotal);
        StoreTotalTax(reading.TotalTax);
        StoreTip(reading.Tip);
        StoreTotal(reading.Total);

        if (!keepRows)
        {
            _items.Clear();
        }

        var sortOrder = 0;

        foreach (var item in reading.Items)
        {
            if (item is null)
            {
                throw new ArgumentException(
                    "A reading's items may not contain a null. A line the provider could not read "
                        + "is a line it did not return.",
                    nameof(reading));
            }

            _items.Add(ReceiptItem.Extracted(Id, item.Values, item.Confidence, sortOrder));
            sortOrder++;
        }

        _vatBreakdown.Clear();

        foreach (var vat in reading.VatBreakdown)
        {
            if (vat is null)
            {
                throw new ArgumentException(
                    "A reading's VAT breakdown may not contain a null. A rate the provider could "
                        + "not read is a rate it did not return.",
                    nameof(reading));
            }

            _vatBreakdown.Add(vat);
        }

        UpdatedAtUtc = Normalise(nowUtc);
    }

    private void CompleteExtractedItems(ReceiptReading reading)
    {
        if (ItemsRemovedByUser || _items.Count == 0 || reading.Items.Count <= _items.Count
            || Total is null || reading.Total?.Value != Total.Value
            || _items.Any(row => row.WasUserCorrected || row.TotalPrice is null)
            || reading.Items.Any(row => row.Values.TotalPrice is null))
        {
            return;
        }

        var amount = Total.Value.Amount;
        bool Balances(decimal sum) => sum == amount
            || (CurrencyCode == "SEK" && decimal.Round(sum, 0, MidpointRounding.AwayFromZero) == amount);

        if (Balances(_items.Sum(row => row.TotalPrice!.Value))
            || !Balances(reading.Items.Sum(row => row.Values.TotalPrice!.Value)))
        {
            return;
        }

        // Establish every match before mutating anything. Never guess which of
        // two equally priced products owns a saved row's identity and category.
        var matched = new Dictionary<int, ReceiptItem>();
        foreach (var existing in _items)
        {
            var matches = reading.Items.Index()
                .Where(pair => existing.MatchesExtraction(pair.Item.Values))
                .Take(2).ToArray();
            if (matches.Length != 1 || !matched.TryAdd(matches[0].Index, existing))
            {
                return;
            }
        }

        _items.Clear();
        foreach (var (index, row) in reading.Items.Index())
        {
            if (matched.TryGetValue(index, out var existing))
            {
                existing.RefreshExtraction(row, index);
                _items.Add(existing);
            }
            else
            {
                _items.Add(ReceiptItem.Extracted(Id, row.Values, row.Confidence, index));
            }
        }
    }

    public bool SetBusinessExpense(bool isBusinessExpense, DateTimeOffset nowUtc)
    {
        if (Status is not (ReceiptStatus.NeedsReview or ReceiptStatus.Confirmed))
        {
            throw new InvalidReceiptOperationException(Id, Status, nameof(SetBusinessExpense));
        }

        if (IsBusinessExpense == isBusinessExpense)
        {
            return false;
        }

        IsBusinessExpense = isBusinessExpense;
        UpdatedAtUtc = Normalise(nowUtc);

        return true;
    }

    public void FileUnder(Merchant merchant, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(merchant);

        if (Status is not (ReceiptStatus.Processing or ReceiptStatus.NeedsReview))
        {
            throw new InvalidReceiptOperationException(Id, Status, nameof(FileUnder));
        }

        if (Merchant?.Value.NormalisedKey is not { } key)
        {
            throw new ArgumentException(
                "A receipt that names no merchant cannot be filed under one. Store the reading "
                    + "first, and file only a receipt that has a merchant name.",
                nameof(merchant));
        }

        if (!string.Equals(key, merchant.NormalisedKey, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"This receipt's merchant name normalises to '{key}', which is not "
                    + $"'{merchant.NormalisedKey}'. A receipt is filed under the shop it names.",
                nameof(merchant));
        }

        MerchantId = merchant.Id;

        UpdatedAtUtc = Normalise(nowUtc);
    }

    public CategoryDecision Categorize(
        IReadOnlyList<CategoryRule> userRules,
        IReadOnlyList<CategoryRule> systemRules,
        CategoryId? merchantDefaultCategoryId,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(userRules);
        ArgumentNullException.ThrowIfNull(systemRules);

        if (Status is not ReceiptStatus.Processing)
        {
            throw new InvalidReceiptOperationException(Id, Status, nameof(Categorize));
        }

        if (CategoryProtectedByUser && CategoryId is { } chosen)
        {
            return new CategoryDecision(chosen, true, []);
        }
        return ClassifyCategory(userRules, systemRules, merchantDefaultCategoryId, nowUtc);
    }

    public CategoryDecision? RefreshAutomaticCategory(
        IReadOnlyList<CategoryRule> userRules,
        IReadOnlyList<CategoryRule> systemRules,
        CategoryId? merchantDefaultCategoryId,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(userRules);
        ArgumentNullException.ThrowIfNull(systemRules);
        return CanRefreshCategory
            ? ClassifyCategory(userRules, systemRules, merchantDefaultCategoryId, nowUtc)
            : null;
    }

    private CategoryDecision ClassifyCategory(
        IReadOnlyList<CategoryRule> userRules,
        IReadOnlyList<CategoryRule> systemRules,
        CategoryId? merchantDefaultCategoryId,
        DateTimeOffset nowUtc)
    {
        var merchantKey = Merchant?.Value.NormalisedKey;

        var personalRule = userRules
            .Where(rule => rule.Scope == CategoryRuleScope.User && rule.UserId == UserId)
            .OrderBy(rule => rule.Priority)
            .FirstOrDefault(rule => MatchesRule(rule, merchantKey));

        CategoryId categoryId;
        IReadOnlyList<CategoryRuleId> appliedRuleIds;
        var fromUserRule = personalRule is not null;

        if (personalRule is not null)
        {
            categoryId = personalRule.CategoryId;
            appliedRuleIds = [personalRule.Id];
        }
        else if (merchantDefaultCategoryId is { } merchantDefault && merchantDefault != Category.FallbackId)
        {
            categoryId = merchantDefault;
            appliedRuleIds = [];
        }
        else
        {
            var systemMerchantRule = systemRules
                .Where(rule => rule.Scope == CategoryRuleScope.System
                    && rule.MatchType is CategoryRuleMatchType.MerchantExact
                        or CategoryRuleMatchType.MerchantContains)
                .OrderBy(rule => rule.MatchType)
                .ThenBy(rule => rule.Priority)
                .FirstOrDefault(rule => MatchesRule(rule, merchantKey));

            if (systemMerchantRule is not null)
            {
                categoryId = systemMerchantRule.CategoryId;
                appliedRuleIds = [systemMerchantRule.Id];
            }
            else
            {
                var itemDecision = CategorizeItems(systemRules);
                categoryId = itemDecision.CategoryId ?? Category.FallbackId;
                appliedRuleIds = itemDecision.AppliedRuleIds;
            }
        }

        CategoryId = categoryId;
        CategoryClassificationRevision = CurrentCategoryClassificationRevision;
        UpdatedAtUtc = Normalise(nowUtc);

        return new CategoryDecision(categoryId, fromUserRule, appliedRuleIds);
    }

    private (CategoryId? CategoryId, IReadOnlyList<CategoryRuleId> AppliedRuleIds) CategorizeItems(
        IReadOnlyList<CategoryRule> systemRules)
    {
        var itemRules = systemRules
            .Where(rule => rule.Scope == CategoryRuleScope.System
                && rule.MatchType == CategoryRuleMatchType.ItemContains)
            .OrderBy(rule => rule.Priority)
            .ToList();

        if (itemRules.Count is 0)
        {
            return (null, []);
        }

        var matchedRules = new List<(ReceiptItem Item, CategoryRule Rule)>();

        foreach (var item in _items)
        {
            item.Categorize(null);
            if (!MerchantName.TryFrom(item.Description, out var description))
            {
                continue;
            }

            var match = itemRules.FirstOrDefault(
                rule => description.NormalisedKey.Contains(rule.Pattern, StringComparison.Ordinal));

            if (match is not null)
            {
                item.Categorize(match.CategoryId);
                matchedRules.Add((item, match));
            }
        }

        var winner = _items
            .Where(item => item.CategoryId is not null)
            .GroupBy(item => item.CategoryId!.Value)
            .Select(group => (CategoryId: group.Key, Share: group.Sum(item => item.TotalPrice ?? 0m)))
            .OrderByDescending(share => share.Share)
            .Select(share => (CategoryId?)share.CategoryId)
            .FirstOrDefault();

        if (winner is null)
        {
            return (null, []);
        }

        var appliedRuleIds = matchedRules
            .Where(matched => matched.Item.CategoryId == winner)
            .Select(matched => matched.Rule.Id)
            .Distinct()
            .ToList();

        return (winner, appliedRuleIds);
    }

    private static bool MatchesRule(CategoryRule rule, string? merchantKey) => rule.MatchType switch
    {
        CategoryRuleMatchType.MerchantExact =>
            merchantKey is not null
                && string.Equals(merchantKey, rule.Pattern, StringComparison.Ordinal),
        CategoryRuleMatchType.MerchantContains =>
            merchantKey is not null && merchantKey.Contains(rule.Pattern, StringComparison.Ordinal),
        _ => throw new NotSupportedException(
            $"Category rule match type '{rule.MatchType}' has no seeded or learned row in "
                + "Kvitton today, and this chain does not know how to apply one that named it "
                + "(spec §12)."),
    };

    public bool CorrectCategory(CategoryId categoryId, DateTimeOffset nowUtc)
    {
        if (Status is not (ReceiptStatus.NeedsReview or ReceiptStatus.Confirmed))
        {
            throw new InvalidReceiptOperationException(Id, Status, nameof(CorrectCategory));
        }

        if (!CategoryProtectedByUser)
        {
            CategoryProtectedByUser = true;
            AnalysisProtectedByUser = true;
            UpdatedAtUtc = Normalise(nowUtc);
        }

        if (CategoryId == categoryId)
        {
            return false;
        }

        CategoryId = categoryId;
        AnalysisProtectedByUser = true;
        UpdatedAtUtc = Normalise(nowUtc);

        return true;
    }

    public void UpdateExtractedData(ReceiptCorrections corrections, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(corrections);

        if (Status is not (ReceiptStatus.NeedsReview or ReceiptStatus.Confirmed))
        {
            throw new InvalidReceiptOperationException(Id, Status, nameof(UpdateExtractedData));
        }

        var currency = DenominationOf(corrections);

        var subtotal = Subtotal;
        var totalTax = TotalTax;
        var tip = Tip;
        var total = Total;

        CurrencyCode = currency;

        StoreMerchant(Corrected(Merchant, corrections.Merchant));
        StoreTransactionDate(Corrected(TransactionDate, corrections.TransactionDate));
        StoreTransactionTime(Corrected(TransactionTime, corrections.TransactionTime));
        StoreSubtotal(CorrectedAmount(subtotal, corrections.Subtotal, currency));
        StoreTotalTax(CorrectedAmount(totalTax, corrections.TotalTax, currency));
        StoreTip(CorrectedAmount(tip, corrections.Tip, currency));
        StoreTotal(CorrectedAmount(total, corrections.Total, currency));

        ApplyItems(corrections.Items);
        RefreshAnalysisIssues(false);
        ReturnDeadlineDate = ReturnDeadline();
        AnalysisProtectedByUser = true;

        UpdatedAtUtc = Normalise(nowUtc);
    }

    private ExtractedField<Money>? Amount(
        decimal? amount,
        decimal? confidence,
        string? originalText,
        bool wasUserCorrected) =>
        amount is { } value && CurrencyCode is { } currency
            ? ExtractedField<Money>.Restore(
                Money.From(value, currency),
                confidence,
                originalText,
                wasUserCorrected)
            : null;

    private void StoreMerchant(ExtractedField<MerchantName>? field)
    {
        if (field?.Value.NormalisedKey != Merchant?.Value.NormalisedKey)
        {
            MerchantId = null;
        }

        MerchantNameRaw = field?.Value.Value;
        MerchantNameConfidence = field?.Confidence;
        MerchantNameOriginalText = field?.OriginalText;
        MerchantNameWasUserCorrected = field?.WasUserCorrected ?? false;
    }

    private void StoreTransactionDate(ExtractedField<DateOnly>? field)
    {
        TransactionDateValue = field?.Value;
        TransactionDateConfidence = field?.Confidence;
        TransactionDateOriginalText = field?.OriginalText;
        TransactionDateWasUserCorrected = field?.WasUserCorrected ?? false;
    }

    private void StoreTransactionTime(ExtractedField<TimeOnly>? field)
    {
        TransactionTimeValue = field?.Value;
        TransactionTimeConfidence = field?.Confidence;
        TransactionTimeOriginalText = field?.OriginalText;
        TransactionTimeWasUserCorrected = field?.WasUserCorrected ?? false;
    }

    private void StoreSubtotal(ExtractedField<Money>? field)
    {
        SubtotalAmount = field?.Value.Amount;
        SubtotalConfidence = field?.Confidence;
        SubtotalOriginalText = field?.OriginalText;
        SubtotalWasUserCorrected = field?.WasUserCorrected ?? false;
    }

    private void StoreTotalTax(ExtractedField<Money>? field)
    {
        TaxAmount = field?.Value.Amount;
        TaxConfidence = field?.Confidence;
        TaxOriginalText = field?.OriginalText;
        TaxWasUserCorrected = field?.WasUserCorrected ?? false;
    }

    private void StoreTip(ExtractedField<Money>? field)
    {
        TipAmount = field?.Value.Amount;
        TipConfidence = field?.Confidence;
        TipOriginalText = field?.OriginalText;
        TipWasUserCorrected = field?.WasUserCorrected ?? false;
    }

    private void StoreTotal(ExtractedField<Money>? field)
    {
        TotalAmount = field?.Value.Amount;
        TotalConfidence = field?.Confidence;
        TotalOriginalText = field?.OriginalText;
        TotalWasUserCorrected = field?.WasUserCorrected ?? false;
    }

    private void ApplyItems(IReadOnlyList<ReceiptItemCorrection> corrections)
    {
        var kept = new List<ReceiptItem>(corrections.Count);
        var sortOrder = 0;

        foreach (var correction in corrections)
        {
            if (correction is null)
            {
                throw new ArgumentException(
                    "A correction's items may not contain a null. A line the user removed is a "
                        + "line that is not in the list.",
                    nameof(corrections));
            }

            if (correction.Id is { } id)
            {
                var existing = _items.SingleOrDefault(item => item.Id == id)
                    ?? throw new ArgumentException(
                        $"Receipt {Id} has no line item {id}.",
                        nameof(corrections));

                if (kept.Contains(existing))
                {
                    throw new ArgumentException(
                        $"Line item {id} appears twice. A line is one line.",
                        nameof(corrections));
                }

                existing.CorrectTo(correction.Values, sortOrder);
                kept.Add(existing);
            }
            else
            {
                kept.Add(ReceiptItem.EnteredByUser(Id, correction.Values, sortOrder));
            }

            sortOrder++;
        }

        ItemsRemovedByUser |= _items.Any(item => !kept.Contains(item));
        _items.Clear();
        _items.AddRange(kept);
    }

    private static string? OneCurrency(ReceiptReading reading)
    {
        string? currency = reading.ItemCurrencyCode;

        foreach (var field in new[] { reading.Total, reading.Subtotal, reading.TotalTax, reading.Tip })
        {
            if (field is null)
            {
                continue;
            }

            var code = field.Value.CurrencyCode;

            if (currency is null)
            {
                currency = code;
                continue;
            }

            if (!string.Equals(currency, code, StringComparison.Ordinal))
            {
                throw new CurrencyMismatchException(currency, code);
            }
        }

        return currency;
    }

    private static string? DenominationOf(ReceiptCorrections corrections)
    {
        var hasAmount = corrections.Subtotal is not null
            || corrections.TotalTax is not null
            || corrections.Tip is not null
            || corrections.Total is not null;

        if (!hasAmount)
        {
            return null;
        }

        if (corrections.CurrencyCode is not { } code)
        {
            throw new ArgumentException(
                "An amount needs a currency. Spec §11.2's default to SEK is the extraction "
                    + "mapper's rule for a provider that read a number and no code, not a "
                    + "currency to put on a receipt on a person's behalf.",
                nameof(corrections));
        }

        return Money.Zero(code).CurrencyCode;
    }

    private static ExtractedField<T>? Corrected<T>(ExtractedField<T>? current, T? value)
        where T : class =>
        value is null
            ? null
            : current?.CorrectedTo(value) ?? ExtractedField<T>.EnteredByUser(value);

    private static ExtractedField<T>? Corrected<T>(ExtractedField<T>? current, T? value)
        where T : struct =>
        value is not { } supplied
            ? null
            : current?.CorrectedTo(supplied) ?? ExtractedField<T>.EnteredByUser(supplied);

    private static ExtractedField<Money>? CorrectedAmount(
        ExtractedField<Money>? current,
        decimal? amount,
        string? currency)
    {
        if (amount is not { } value || currency is null)
        {
            return null;
        }

        var money = Money.From(value, currency);

        return current?.CorrectedTo(money) ?? ExtractedField<Money>.EnteredByUser(money);
    }

    private DateTimeOffset Transition(
        string trigger,
        ReceiptStatus to,
        DateTimeOffset nowUtc,
        params ReadOnlySpan<ReceiptStatus> from)
    {
        if (!from.Contains(Status))
        {
            throw new InvalidReceiptTransitionException(Id, Status, to, trigger);
        }

        if (!ReceiptTransitions.IsAllowed(Status, to))
        {
            throw new InvalidReceiptTransitionException(Id, Status, to, trigger);
        }

        Status = to;
        UpdatedAtUtc = Normalise(nowUtc);

        if (to is not ReceiptStatus.WaitingForQuota)
        {
            WaitingReason = null;
            NextAutomaticRetryAtUtc = null;
        }

        if (to is not ReceiptStatus.Failed)
        {
            FailureReason = null;
        }

        if (to is ReceiptStatus.NeedsReview or ReceiptStatus.Confirmed or ReceiptStatus.Failed)
        {
            WaitingSinceUtc = null;
        }

        return UpdatedAtUtc;
    }

    private static DateTimeOffset Normalise(DateTimeOffset instant) => instant.ToUniversalTime();
}
