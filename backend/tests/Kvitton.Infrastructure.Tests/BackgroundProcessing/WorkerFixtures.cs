using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Application.Reminders;
using Kvitton.Application.Retention;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

internal sealed class StubReceiptQueue : IReceiptRepository
{
    private readonly IEnumerator<QueuedReceipt> _waiting;

    private StubReceiptQueue(IEnumerable<QueuedReceipt> waiting) => _waiting = waiting.GetEnumerator();

    public int Reads { get; private set; }

    public List<CancellationToken> Tokens { get; } = [];

    public Action? OnRead { get; set; }

    public TaskCompletionSource Emptied { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static StubReceiptQueue Holding(int count)
    {
        var owner = Guid.NewGuid();

        return new StubReceiptQueue(
            Enumerable.Range(0, count).Select(_ => new QueuedReceipt(ReceiptId.New(), owner)));
    }

    public static StubReceiptQueue Of(params Guid[] owners) =>
        new(owners.Select(owner => new QueuedReceipt(ReceiptId.New(), owner)));

    public static StubReceiptQueue Deep() => new(Deeply());

    public Task<QueuedReceipt?> FindNextQueuedAsync(CancellationToken cancellationToken = default)
    {
        Reads++;
        Tokens.Add(cancellationToken);

        OnRead?.Invoke();

        if (!_waiting.MoveNext())
        {
            Emptied.TrySetResult();

            return Task.FromResult<QueuedReceipt?>(null);
        }

        return Task.FromResult<QueuedReceipt?>(_waiting.Current);
    }

    public void Add(Receipt receipt) => throw new NotSupportedException();

    public bool HasImage { get; set; } = true;

    public Task<IReadOnlyList<ReceiptId>> WithStoredImagesAsync(
        Guid userId, IReadOnlyCollection<ReceiptId> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ReceiptId>>(HasImage ? [.. ids] : []);

    public Task<Receipt?> FindAsync(
        ReceiptId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ExactDuplicateMatch?> FindDuplicateAsync(
        FileHash fileHash,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<FuzzyDuplicateCandidate>> FindFuzzyDuplicatesAsync(
        FuzzyDuplicateCriteria criteria,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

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
        DateOnly? to = null) =>
        throw new NotSupportedException();

    public Task<int> CountAsync(
        Guid userId,
        ReceiptStatus status,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Receipt>> FindWithLocationAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Receipt>> FindQueuedAsync(
        int limit,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Receipt>> FindRequeueableAsync(
        IReadOnlyCollection<ReceiptWaitingReason> reasonsDueNow,
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Receipt>> FindStuckProcessingAsync(
        DateTimeOffset claimedBeforeUtc,
        int limit,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    private static IEnumerable<QueuedReceipt> Deeply()
    {
        var owner = Guid.NewGuid();

        for (var index = 0; index < 1000; index++)
        {
            yield return new QueuedReceipt(ReceiptId.New(), owner);
        }
    }
}

internal sealed class StubDispatcher : IDispatcher
{
    private readonly Func<ProcessReceipt, int, Result<ReceiptProcessingResult>> _answer;

    private StubDispatcher(Func<ProcessReceipt, int, Result<ReceiptProcessingResult>> answer) =>
        _answer = answer;

    public List<ProcessReceipt> Sent { get; } = [];

    public TaskCompletionSource First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Second { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static StubDispatcher Extracting() => new((_, _) => ReceiptProcessingResult.Extracted());

    public static StubDispatcher Answering(ReceiptProcessingResult result) => new((_, _) => result);

    public static StubDispatcher Capping(Guid capped) =>
        new((request, _) => request.UserId == capped
            ? ReceiptProcessingResult.Waiting(ReceiptWaitingReason.UserMonthlyCapReached)
            : ReceiptProcessingResult.Extracted());

    public static StubDispatcher Failing(Error error) =>
        new((_, _) => Result<ReceiptProcessingResult>.Failure(error));

    public static StubDispatcher ThrowingOnce() =>
        new((_, index) => index is 1
            ? throw new InvalidOperationException("the claim lost its race")
            : ReceiptProcessingResult.Extracted());

    public Task<TResponse> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
        where TResponse : IFailable<TResponse>
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request is not ProcessReceipt processing)
        {
            throw new NotSupportedException(
                $"The worker sent {request.GetType().Name}, which is not ProcessReceipt.");
        }

        Sent.Add(processing);

        if (Sent.Count is 1)
        {
            First.TrySetResult();
        }
        else if (Sent.Count is 2)
        {
            Second.TrySetResult();
        }

        var answer = _answer(processing, Sent.Count);

        return Task.FromResult((TResponse)(object)answer);
    }
}

internal sealed class StubRequeueDispatcher : IDispatcher
{
    private readonly Func<int, Result<RequeuedWaitingReceipts>> _answer;

    private StubRequeueDispatcher(Func<int, Result<RequeuedWaitingReceipts>> answer) =>
        _answer = answer;

    public int Passes { get; private set; }

    public List<CancellationToken> Tokens { get; } = [];

    public Action? OnPass { get; set; }

    public TaskCompletionSource First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Second { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static StubRequeueDispatcher Requeueing(int count = 0) =>
        new(_ => new RequeuedWaitingReceipts(count));

    public static StubRequeueDispatcher Failing(Error error) =>
        new(_ => Result<RequeuedWaitingReceipts>.Failure(error));

    public static StubRequeueDispatcher ThrowingOnce() =>
        new(pass => pass is 1
            ? throw new InvalidOperationException("the batch lost its rowversion race")
            : new RequeuedWaitingReceipts(0));

    public Task<TResponse> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
        where TResponse : IFailable<TResponse>
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request is not RequeueWaitingReceipts)
        {
            throw new NotSupportedException(
                $"The scheduler sent {request.GetType().Name}, which is not RequeueWaitingReceipts.");
        }

        Passes++;
        Tokens.Add(cancellationToken);

        if (Passes is 1)
        {
            First.TrySetResult();
        }
        else if (Passes is 2)
        {
            Second.TrySetResult();
        }

        OnPass?.Invoke();

        var answer = _answer(Passes);

        return Task.FromResult((TResponse)(object)answer);
    }
}

internal sealed class StubRecoveryDispatcher : IDispatcher
{
    private readonly Func<int, Result<RecoveredStuckReceipts>> _answer;

    private StubRecoveryDispatcher(Func<int, Result<RecoveredStuckReceipts>> answer) =>
        _answer = answer;

    public int Passes { get; private set; }

    public List<CancellationToken> Tokens { get; } = [];

    public List<TimeSpan> Timeouts { get; } = [];

    public Action? OnPass { get; set; }

    public TaskCompletionSource First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Second { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static StubRecoveryDispatcher FindingNothing() =>
        new(_ => new RecoveredStuckReceipts(0, 0));

    public static StubRecoveryDispatcher Recovering(int requeued, int failed) =>
        new(_ => new RecoveredStuckReceipts(requeued, failed));

    public static StubRecoveryDispatcher Failing(Error error) =>
        new(_ => Result<RecoveredStuckReceipts>.Failure(error));

    public static StubRecoveryDispatcher ThrowingOnce() =>
        new(pass => pass is 1
            ? throw new InvalidOperationException("the batch lost its rowversion race")
            : new RecoveredStuckReceipts(0, 0));

    public Task<TResponse> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
        where TResponse : IFailable<TResponse>
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request is not RecoverStuckReceipts recovery)
        {
            throw new NotSupportedException(
                $"The worker sent {request.GetType().Name}, which is not RecoverStuckReceipts.");
        }

        Passes++;
        Tokens.Add(cancellationToken);
        Timeouts.Add(recovery.Timeout);

        if (Passes is 1)
        {
            First.TrySetResult();
        }
        else if (Passes is 2)
        {
            Second.TrySetResult();
        }

        OnPass?.Invoke();

        var answer = _answer(Passes);

        return Task.FromResult((TResponse)(object)answer);
    }
}

internal sealed class StubQuotaPeriodRenewal : IQuotaPeriodRenewalService
{
    private const string PeriodKey = "2026-08";

    private readonly Func<int, QuotaPeriodRenewal> _answer;

    private StubQuotaPeriodRenewal(Func<int, QuotaPeriodRenewal> answer) => _answer = answer;

    public int Passes { get; private set; }

    public List<CancellationToken> Tokens { get; } = [];

    public List<DateTimeOffset> Instants { get; } = [];

    public Action? OnPass { get; set; }

    public TaskCompletionSource First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static StubQuotaPeriodRenewal AlreadyOpen() =>
        new(_ => new QuotaPeriodRenewal(QuotaPeriodRenewalOutcome.AlreadyOpen, PeriodKey));

    public static StubQuotaPeriodRenewal OpeningOnce() =>
        new(pass => new QuotaPeriodRenewal(
            pass is 1 ? QuotaPeriodRenewalOutcome.Opened : QuotaPeriodRenewalOutcome.AlreadyOpen,
            PeriodKey));

    public static StubQuotaPeriodRenewal ThrowingOnce() =>
        new(pass => pass is 1
            ? throw new InvalidOperationException("the ledger is unreachable")
            : new QuotaPeriodRenewal(QuotaPeriodRenewalOutcome.AlreadyOpen, PeriodKey));

    public Task<QuotaPeriodRenewal> EnsureCurrentPeriodAsync(
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        Passes++;
        Tokens.Add(cancellationToken);
        Instants.Add(nowUtc);

        if (Passes is 1)
        {
            First.TrySetResult();
        }

        OnPass?.Invoke();

        return Task.FromResult(_answer(Passes));
    }
}

internal sealed class StubGeocodingDispatcher : IDispatcher
{
    private readonly Func<int, Result<GeocodedMerchants>> _answer;

    private StubGeocodingDispatcher(Func<int, Result<GeocodedMerchants>> answer) => _answer = answer;

    public int Passes { get; private set; }

    public List<CancellationToken> Tokens { get; } = [];

    public Action? OnPass { get; set; }

    public TaskCompletionSource First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Second { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static StubGeocodingDispatcher FindingNothing() =>
        new(_ => new GeocodedMerchants(0, 0, 0));

    public static StubGeocodingDispatcher Geocoding(int succeeded, int notFound, int failed) =>
        new(_ => new GeocodedMerchants(succeeded, notFound, failed));

    public static StubGeocodingDispatcher Failing(Error error) =>
        new(_ => Result<GeocodedMerchants>.Failure(error));

    public static StubGeocodingDispatcher ThrowingOnce() =>
        new(pass => pass is 1
            ? throw new InvalidOperationException("Nominatim could not be reached")
            : new GeocodedMerchants(0, 0, 0));

    public Task<TResponse> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
        where TResponse : IFailable<TResponse>
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request is not GeocodePendingMerchants)
        {
            throw new NotSupportedException(
                $"The worker sent {request.GetType().Name}, which is not GeocodePendingMerchants.");
        }

        Passes++;
        Tokens.Add(cancellationToken);

        if (Passes is 1)
        {
            First.TrySetResult();
        }
        else if (Passes is 2)
        {
            Second.TrySetResult();
        }

        OnPass?.Invoke();

        var answer = _answer(Passes);

        return Task.FromResult((TResponse)(object)answer);
    }
}

internal sealed class StubReminderDispatcher : IDispatcher
{
    private readonly Func<int, Result<ExpiryRemindersSent>> _answer;

    private StubReminderDispatcher(Func<int, Result<ExpiryRemindersSent>> answer) => _answer = answer;

    public int Passes { get; private set; }

    public List<CancellationToken> Tokens { get; } = [];

    public List<DateOnly> Days { get; } = [];

    public Action? OnPass { get; set; }

    public TaskCompletionSource First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Second { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static StubReminderDispatcher SendingNothing() =>
        new(_ => new ExpiryRemindersSent(0, 0, 0));

    public static StubReminderDispatcher Sending(int users, int warranties, int returnWindows) =>
        new(_ => new ExpiryRemindersSent(users, warranties, returnWindows));

    public static StubReminderDispatcher Failing(Error error) =>
        new(_ => Result<ExpiryRemindersSent>.Failure(error));

    public static StubReminderDispatcher ThrowingOnce() =>
        new(pass => pass is 1
            ? throw new InvalidOperationException("a mail server refused the message")
            : new ExpiryRemindersSent(0, 0, 0));

    public Task<TResponse> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
        where TResponse : IFailable<TResponse>
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request is not SendExpiryReminders reminders)
        {
            throw new NotSupportedException(
                $"The worker sent {request.GetType().Name}, which is not SendExpiryReminders.");
        }

        Passes++;
        Tokens.Add(cancellationToken);
        Days.Add(reminders.Today);

        if (Passes is 1)
        {
            First.TrySetResult();
        }
        else if (Passes is 2)
        {
            Second.TrySetResult();
        }

        OnPass?.Invoke();

        var answer = _answer(Passes);

        return Task.FromResult((TResponse)(object)answer);
    }
}

internal sealed class StubRetentionDispatcher : IDispatcher
{
    private readonly Func<int, Result<PurgedExpiredData>> _answer;

    private StubRetentionDispatcher(Func<int, Result<PurgedExpiredData>> answer) => _answer = answer;

    public int Passes { get; private set; }

    public List<CancellationToken> Tokens { get; } = [];

    public Action? OnPass { get; set; }

    public TaskCompletionSource First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Second { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static StubRetentionDispatcher RemovingNothing() =>
        new(_ => new PurgedExpiredData(0, 0));

    public static StubRetentionDispatcher Removing(int receipts, int refreshTokens) =>
        new(_ => new PurgedExpiredData(receipts, refreshTokens));

    public static StubRetentionDispatcher Failing(Error error) =>
        new(_ => Result<PurgedExpiredData>.Failure(error));

    public static StubRetentionDispatcher ThrowingOnce() =>
        new(pass => pass is 1
            ? throw new InvalidOperationException("the database is unreachable")
            : new PurgedExpiredData(0, 0));

    public Task<TResponse> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
        where TResponse : IFailable<TResponse>
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request is not PurgeExpiredData)
        {
            throw new NotSupportedException(
                $"The worker sent {request.GetType().Name}, which is not PurgeExpiredData.");
        }

        Passes++;
        Tokens.Add(cancellationToken);

        if (Passes is 1)
        {
            First.TrySetResult();
        }
        else if (Passes is 2)
        {
            Second.TrySetResult();
        }

        OnPass?.Invoke();

        var answer = _answer(Passes);

        return Task.FromResult((TResponse)(object)answer);
    }
}
