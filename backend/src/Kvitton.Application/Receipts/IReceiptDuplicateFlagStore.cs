using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public enum DuplicateMatchKind : byte
{
    ExactHash = 1,

    Fuzzy = 2,
}

public enum DuplicateResolution : byte
{
    Pending = 1,

    KeptBoth = 2,

    Discarded = 3,
}

public sealed record NewDuplicateFlag(
    ReceiptId ReceiptId,
    ReceiptId MatchedReceiptId,
    DuplicateMatchKind Kind,
    decimal Score,
    DateTimeOffset DetectedAtUtc,
    DuplicateResolution Resolution,
    DateTimeOffset? ResolvedAtUtc)
{
    public const decimal ExactHashScore = 1m;
}

public sealed record DuplicateFlag(
    ReceiptId MatchedReceiptId,
    DuplicateMatchKind Kind,
    decimal Score,
    DateTimeOffset DetectedAtUtc,
    DuplicateResolution Resolution,
    DateTimeOffset? ResolvedAtUtc);

public enum DuplicateFlagOutcome : byte
{
    Resolved = 1,

    NotFlagged = 2,

    AlreadyResolved = 3,
}

public interface IReceiptDuplicateFlagStore
{
    public void Add(NewDuplicateFlag flag);

    public Task<IReadOnlyList<ReceiptId>> ListMatchedAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<DuplicateFlag>> ListAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default);

    public Task<DuplicateFlagOutcome> ResolveAsync(
        ReceiptId receiptId,
        ReceiptId matchedReceiptId,
        DuplicateResolution resolution,
        DateTimeOffset resolvedAtUtc,
        CancellationToken cancellationToken = default);
}
