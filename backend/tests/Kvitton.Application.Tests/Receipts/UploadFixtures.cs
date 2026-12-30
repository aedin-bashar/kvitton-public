using Kvitton.Application.Common;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Tests.Receipts;

internal static class UploadBytes
{
    public static byte[] Jpeg(int length = 64)
    {
        var bytes = new byte[Math.Max(length, 5)];

        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        bytes[^2] = 0xFF;
        bytes[^1] = 0xD9;

        return bytes;
    }

    public static byte[] TruncatedJpeg() => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

    public static byte[] NotAnImage() => [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37];
}

internal sealed class FakeReceiptRepository : IReceiptRepository
{
    public List<Receipt> Added { get; } = [];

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

    public List<(FileHash Hash, Guid UserId, ExactDuplicateMatch Match)> Duplicates { get; } = [];

    public CancellationToken LastDuplicateToken { get; private set; }

    public List<(FileHash Hash, Guid UserId)> LookedUp { get; } = [];

    public Task<ExactDuplicateMatch?> FindDuplicateAsync(
        FileHash fileHash,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        LastDuplicateToken = cancellationToken;

        LookedUp.Add((fileHash, userId));

        var match = Duplicates
            .Where(candidate => candidate.Hash == fileHash && candidate.UserId == userId)
            .Select(candidate => candidate.Match)
            .FirstOrDefault();

        return Task.FromResult(match);
    }

    public List<(Guid UserId, FuzzyDuplicateCandidate Candidate)> FuzzyCandidates { get; } = [];

    public FuzzyDuplicateCriteria? LastFuzzySearch { get; private set; }

    public CancellationToken LastFuzzyToken { get; private set; }

    public Task<IReadOnlyList<FuzzyDuplicateCandidate>> FindFuzzyDuplicatesAsync(
        FuzzyDuplicateCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        LastFuzzySearch = criteria;
        LastFuzzyToken = cancellationToken;

        IReadOnlyList<FuzzyDuplicateCandidate> candidates =
        [
            .. FuzzyCandidates
                .Where(candidate => candidate.UserId == criteria.UserId)
                .Select(candidate => candidate.Candidate)
                .Where(candidate => candidate.Id != criteria.Excluding),
        ];

        return Task.FromResult(candidates);
    }

    public MerchantId? LastListMerchant { get; private set; }

    public ReceiptTextSearch? LastListSearch { get; private set; }

    public (Guid UserId, ReceiptStatus? Status, ReceiptCategoryFilter Category, ReceiptListOrder Order, int Skip, int Take)? LastList
    {
        get;
        private set;
    }

    public CancellationToken LastListToken { get; private set; }

    public List<(Guid UserId, ReceiptListItem Item)> Listed { get; } = [];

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
        LastListToken = cancellationToken;

        var matching = Listed
            .Where(candidate => candidate.UserId == userId)
            .Select(candidate => candidate.Item)
            .Where(item => status is null || item.Status == status)
            .ToList();

        var page = order is ReceiptListOrder.OldestFirst
            ? matching.OrderBy(item => item.UploadedAtUtc).ThenBy(item => item.Id.Value)
            : matching.OrderByDescending(item => item.UploadedAtUtc).ThenByDescending(item => item.Id.Value);

        return Task.FromResult(new ReceiptListPage(
            [.. page.Skip(skip).Take(take)],
            matching.Count));
    }

    public List<(Guid UserId, ReceiptStatus Status)> Counted { get; } = [];

    public CancellationToken LastCountToken { get; private set; }

    public Task<int> CountAsync(
        Guid userId,
        ReceiptStatus status,
        CancellationToken cancellationToken = default)
    {
        Counted.Add((userId, status));
        LastCountToken = cancellationToken;

        return Task.FromResult(
            Added.Count(receipt => receipt.UserId == userId && receipt.Status == status));
    }

    public CancellationToken LastWithLocationToken { get; private set; }

    public Task<IReadOnlyList<Receipt>> FindWithLocationAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        LastWithLocationToken = cancellationToken;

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

    public int QueueReads { get; private set; }

    public CancellationToken LastQueueToken { get; private set; }

    public Task<QueuedReceipt?> FindNextQueuedAsync(CancellationToken cancellationToken = default)
    {
        QueueReads++;
        LastQueueToken = cancellationToken;

        var next = Added
            .Where(receipt => receipt.Status is ReceiptStatus.Queued)
            .OrderBy(receipt => receipt.CreatedAtUtc)
            .ThenBy(receipt => receipt.Id.Value)
            .Select(receipt => new QueuedReceipt(receipt.Id, receipt.UserId))
            .FirstOrDefault();

        return Task.FromResult(next);
    }

    public List<int> QueueSweeps { get; } = [];

    public CancellationToken LastSweepToken { get; private set; }

    public Action? OnQueueSweep { get; set; }

    public Task<IReadOnlyList<Receipt>> FindQueuedAsync(
        int limit,
        CancellationToken cancellationToken = default)
    {
        QueueSweeps.Add(limit);
        LastSweepToken = cancellationToken;

        OnQueueSweep?.Invoke();

        IReadOnlyList<Receipt> queued =
        [
            .. Added
                .Where(receipt => receipt.Status is ReceiptStatus.Queued)
                .OrderBy(receipt => receipt.CreatedAtUtc)
                .ThenBy(receipt => receipt.Id.Value)
                .Take(limit),
        ];

        return Task.FromResult(queued);
    }

    public List<(IReadOnlyCollection<ReceiptWaitingReason> Reasons, DateTimeOffset DueAtUtc, int Limit)> Requeueable
    {
        get;
    } = [];

    public CancellationToken LastRequeueableToken { get; private set; }

    public int? RequeueableLimit { get; set; }

    public Task<IReadOnlyList<Receipt>> FindRequeueableAsync(
        IReadOnlyCollection<ReceiptWaitingReason> reasonsDueNow,
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken = default)
    {
        Requeueable.Add((reasonsDueNow, dueAtUtc, limit));
        LastRequeueableToken = cancellationToken;

        IReadOnlyList<Receipt> due =
        [
            .. Added
                .Where(receipt => receipt.Status is ReceiptStatus.WaitingForQuota)
                .Where(receipt =>
                    (receipt.WaitingReason is not null
                        && reasonsDueNow.Contains(receipt.WaitingReason.Value))
                    || receipt.NextAutomaticRetryAtUtc is null
                    || receipt.NextAutomaticRetryAtUtc <= dueAtUtc)
                .OrderBy(receipt => receipt.WaitingSinceUtc)
                .ThenBy(receipt => receipt.Id.Value)
                .Take(Math.Min(limit, RequeueableLimit ?? limit)),
        ];

        return Task.FromResult(due);
    }

    public List<(DateTimeOffset ClaimedBeforeUtc, int Limit)> StuckReads { get; } = [];

    public CancellationToken LastStuckToken { get; private set; }

    public int? StuckLimit { get; set; }

    public Task<IReadOnlyList<Receipt>> FindStuckProcessingAsync(
        DateTimeOffset claimedBeforeUtc,
        int limit,
        CancellationToken cancellationToken = default)
    {
        StuckReads.Add((claimedBeforeUtc, limit));
        LastStuckToken = cancellationToken;

        IReadOnlyList<Receipt> stuck =
        [
            .. Added
                .Where(receipt => receipt.Status is ReceiptStatus.Processing)
                .Where(receipt =>
                    receipt.LastProcessingAttemptAtUtc is null
                    || receipt.LastProcessingAttemptAtUtc < claimedBeforeUtc)
                .OrderBy(receipt => receipt.LastProcessingAttemptAtUtc ?? DateTimeOffset.MinValue)
                .ThenBy(receipt => receipt.Id.Value)
                .Take(Math.Min(limit, StuckLimit ?? limit)),
        ];

        return Task.FromResult(stuck);
    }
}

internal sealed class FakeReceiptImageStore : IReceiptImageStore
{
    public List<NewReceiptImage> Added { get; } = [];

    public List<(ReceiptId ReceiptId, Guid UserId, byte[] Content, string ContentType)> Stored
    {
        get;
    } = [];

    public List<(ReceiptId ReceiptId, Guid UserId)> Opened { get; } = [];

    public CancellationToken LastOpenToken { get; private set; }

    public List<MemoryStream> Handed { get; } = [];

    public void Add(NewReceiptImage image) => Added.Add(image);

    public Task<ReceiptImageContent?> OpenAsync(
        ReceiptId receiptId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        Opened.Add((receiptId, userId));
        LastOpenToken = cancellationToken;

        var matches = Stored
            .Where(candidate => candidate.ReceiptId == receiptId && candidate.UserId == userId)
            .ToArray();

        if (matches.Length == 0)
        {
            return Task.FromResult<ReceiptImageContent?>(null);
        }

        var (_, _, content, contentType) = matches[0];

        var stream = new MemoryStream(content, writable: false);

        Handed.Add(stream);

        return Task.FromResult<ReceiptImageContent?>(new ReceiptImageContent(
            stream,
            contentType,
            content.Length,
            FileHash.Compute(content)));
    }

    public Task<ReceiptImageContent?> OpenThumbnailAsync(
        ReceiptId receiptId,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<ReceiptImageContent?>(null);
}

internal sealed class FakeReceiptDuplicateFlagStore : IReceiptDuplicateFlagStore
{
    public List<NewDuplicateFlag> Added { get; } = [];

    public List<(ReceiptId ReceiptId, ReceiptId MatchedReceiptId)> Existing { get; } = [];

    public List<(ReceiptId ReceiptId, CancellationToken Token)> Reads { get; } = [];

    public List<(ReceiptId ReceiptId, CancellationToken Token)> RowReads { get; } = [];

    public void Add(NewDuplicateFlag flag) => Added.Add(flag);

    public Task<IReadOnlyList<ReceiptId>> ListMatchedAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default)
    {
        Reads.Add((receiptId, cancellationToken));

        IReadOnlyList<ReceiptId> matched =
        [
            .. Existing
                .Where(flag => flag.ReceiptId == receiptId)
                .Select(flag => flag.MatchedReceiptId),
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
        RowReads.Add((receiptId, cancellationToken));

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

        return Task.FromResult(DuplicateFlagOutcome.Resolved);
    }
}

internal sealed class FakeReceiptProcessingAttemptStore : IReceiptProcessingAttemptStore
{
    public List<NewProcessingAttempt> Added { get; } = [];

    public void Add(NewProcessingAttempt attempt) => Added.Add(attempt);
}

internal sealed class FakeReceiptImageProcessor : IReceiptImageProcessor
{
    private readonly Func<byte[], ReceiptImageFormat, Result<ProcessedReceiptImage>> _answer;

    public FakeReceiptImageProcessor(
        Func<byte[], ReceiptImageFormat, Result<ProcessedReceiptImage>>? answer = null) =>
        _answer = answer ?? PassThrough;

    public List<(byte[] Content, ReceiptImageFormat Format)> Calls { get; } = [];

    public CancellationToken LastToken { get; private set; }

    public static FakeReceiptImageProcessor Refusing(Error error) =>
        new((_, _) => Result<ProcessedReceiptImage>.Failure(error));

    public static FakeReceiptImageProcessor Converting(byte[] output) =>
        new((_, format) => new ProcessedReceiptImage(
            output,
            ReceiptImageFormats.StoredContentType(format),
            Width: 1200,
            Height: 1600,
            Thumbnail: [1, 2, 3]));

    public static FakeReceiptImageProcessor Producing(int storedBytes) =>
        new((_, format) => new ProcessedReceiptImage(
            new byte[storedBytes],
            ReceiptImageFormats.StoredContentType(format),
            Width: 1200,
            Height: 1600,
            Thumbnail: [1, 2, 3]));

    public Result<ProcessedReceiptImage> Process(
        byte[] content,
        ReceiptImageFormat format,
        CancellationToken cancellationToken = default)
    {
        Calls.Add((content, format));
        LastToken = cancellationToken;

        return _answer(content, format);
    }

    private static Result<ProcessedReceiptImage> PassThrough(
        byte[] content,
        ReceiptImageFormat format) =>
        new ProcessedReceiptImage(
            content,
            ReceiptImageFormats.StoredContentType(format),
            Width: 1200,
            Height: 1600,
            Thumbnail: [1, 2, 3]);
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    private readonly FakeReceiptRepository _receipts;

    public FakeUnitOfWork(FakeReceiptRepository receipts) => _receipts = receipts;

    public List<ReceiptStatus> StatusAtEachSave { get; } = [];

    public List<int> ImagesStagedAtEachSave { get; } = [];

    public List<int> FlagsStagedAtEachSave { get; } = [];

    public List<int> AttemptsStagedAtEachSave { get; } = [];

    public FakeReceiptImageStore? Images { get; set; }

    public FakeReceiptDuplicateFlagStore? DuplicateFlags { get; set; }

    public FakeReceiptProcessingAttemptStore? Attempts { get; set; }

    public int Saves => StatusAtEachSave.Count;

    public CancellationToken LastToken { get; private set; }

    public Action? OnSave { get; set; }

    public bool Throws { get; set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        LastToken = cancellationToken;

        if (Throws)
        {
            throw new InvalidOperationException("the batch lost its rowversion race");
        }

        StatusAtEachSave.Add(_receipts.Added.Count == 0
            ? ReceiptStatus.Uploaded
            : _receipts.Added[^1].Status);

        ImagesStagedAtEachSave.Add(Images?.Added.Count ?? 0);
        FlagsStagedAtEachSave.Add(DuplicateFlags?.Added.Count ?? 0);
        AttemptsStagedAtEachSave.Add(Attempts?.Added.Count ?? 0);

        OnSave?.Invoke();

        return Task.CompletedTask;
    }
}

internal sealed class FakeClock : IClock
{
    public FakeClock(DateTimeOffset now) => UtcNow = now;

    public DateTimeOffset UtcNow { get; set; }
}

internal sealed record TestUploadLimits(int MaxUploadBytes, int MaxStoredBytes)
    : IReceiptUploadLimits
{
    public static TestUploadLimits Default { get; } = new(10 * 1024 * 1024, 4 * 1024 * 1024);
}
