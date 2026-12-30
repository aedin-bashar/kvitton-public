using Kvitton.Application.Common;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record ExactDuplicateMatch(
    ReceiptId Id,
    ReceiptStatus Status,
    DateTimeOffset UploadedAtUtc);

public sealed record FuzzyDuplicateCriteria(
    Guid UserId,
    ReceiptId Excluding,
    MerchantId MerchantId,
    DateOnly TransactionDate,
    Money Total)
{
    public const int DayTolerance = 1;

    public const decimal AmountTolerance = 0.01m;

    public const decimal BestScore = 0.9m;

    public const decimal DayPenalty = 0.15m;

    public const decimal AmountPenalty = 0.05m;

    public static FuzzyDuplicateCriteria? For(Receipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);

        return receipt is { MerchantId: { } merchant, TransactionDate: { } date, Total: { } total }
            ? new FuzzyDuplicateCriteria(
                receipt.UserId,
                receipt.Id,
                merchant,
                date.Value,
                total.Value)
            : null;
    }

    public DateOnly EarliestDate => TransactionDate.AddDays(-DayTolerance);

    public DateOnly LatestDate => TransactionDate.AddDays(DayTolerance);

    public decimal LowestTotal => Total.Amount - AmountTolerance;

    public decimal HighestTotal => Total.Amount + AmountTolerance;

    public decimal ScoreOf(FuzzyDuplicateCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        var days = Math.Abs(candidate.TransactionDate.DayNumber - TransactionDate.DayNumber);

        var apart = candidate.TotalAmount != Total.Amount;

        return BestScore - (days * DayPenalty) - (apart ? AmountPenalty : decimal.Zero);
    }
}

public sealed record FuzzyDuplicateCandidate(
    ReceiptId Id,
    DateOnly TransactionDate,
    decimal TotalAmount);

public sealed record ReceiptListItem(
    ReceiptId Id,
    ReceiptStatus Status,
    ReceiptWaitingReason? WaitingReason,
    ReceiptFailureReason? FailureReason,
    DateTimeOffset? NextAutomaticRetryAtUtc,
    DateTimeOffset UploadedAtUtc,
    string? MerchantName = null,
    decimal? TotalAmount = null,
    string? CurrencyCode = null,
    string? MerchantAddress = null,
    DateOnly? PurchaseDate = null,
    TimeOnly? PurchaseTime = null,
    ReceiptReanalysis? Reanalysis = null,
    string? CategoryNameSv = null,
    string? CategoryNameEn = null);

public sealed record ReceiptListPage(IReadOnlyList<ReceiptListItem> Items, int TotalCount);

public enum ReceiptListOrder
{
    NewestFirst = 0,

    OldestFirst = 1,
    MerchantAscending,
    MerchantDescending,
    AmountAscending,
    AmountDescending,
    CurrencyAscending,
    CurrencyDescending,
    AddressAscending,
    AddressDescending,
    PurchaseDateAscending,
    PurchaseDateDescending,
    StatusAscending,
    StatusDescending,
}

public sealed record QueuedReceipt(ReceiptId Id, Guid UserId);

public interface IReceiptRepository
{
    public void Add(Receipt receipt);

    public Task<IReadOnlyList<ReceiptId>> WithStoredImagesAsync(
        Guid userId, IReadOnlyCollection<ReceiptId> ids, CancellationToken cancellationToken = default);

    public Task<Receipt?> FindAsync(
        ReceiptId id,
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<ExactDuplicateMatch?> FindDuplicateAsync(
        FileHash fileHash,
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<FuzzyDuplicateCandidate>> FindFuzzyDuplicatesAsync(
        FuzzyDuplicateCriteria criteria,
        CancellationToken cancellationToken = default);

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
        DateOnly? to = null);

    public Task<int> CountAsync(
        Guid userId,
        ReceiptStatus status,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<Receipt>> FindWithLocationAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<QueuedReceipt?> FindNextQueuedAsync(CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<Receipt>> FindQueuedAsync(
        int limit,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<Receipt>> FindRequeueableAsync(
        IReadOnlyCollection<ReceiptWaitingReason> reasonsDueNow,
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<Receipt>> FindStuckProcessingAsync(
        DateTimeOffset claimedBeforeUtc,
        int limit,
        CancellationToken cancellationToken = default);
}
