using Kvitton.Application.Quotas;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Tests.Receipts;

internal sealed class StubReceiptAnalyzer : IReceiptAnalyzer
{
    private readonly Func<ReceiptAnalysisRequest, ReceiptAnalysisResult> _answer;

    private StubReceiptAnalyzer(Func<ReceiptAnalysisRequest, ReceiptAnalysisResult> answer) =>
        _answer = answer;

    public List<ReceiptAnalysisRequest> Requests { get; } = [];

    public CancellationToken LastToken { get; private set; }

    public Action? OnAnalyze { get; set; }

    public static StubReceiptAnalyzer Reading() =>
        new(_ => ReceiptAnalysisResult.Succeeded(new ExtractedReceipt()));

    public static StubReceiptAnalyzer Answering(ReceiptAnalysisResult result) => new(_ => result);

    public static StubReceiptAnalyzer Throwing() =>
        new(_ => throw new InvalidOperationException("the provider adapter is broken"));

    public static StubReceiptAnalyzer Cancelling() =>
        new(_ => throw new OperationCanceledException());

    public Task<ReceiptAnalysisResult> AnalyzeAsync(
        ReceiptAnalysisRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        Requests.Add(request);
        LastToken = cancellationToken;

        OnAnalyze?.Invoke();

        return Task.FromResult(_answer(request));
    }
}

internal sealed class FakeQuotaPeriodExhaustionService : IQuotaPeriodExhaustionService
{
    public List<(string PeriodKey, DateTimeOffset NowUtc)> Closed { get; } = [];

    public CancellationToken LastToken { get; private set; }

    public Action? OnClose { get; set; }

    public bool Throws { get; set; }

    public Task<QuotaPeriodExhaustion> RecordProviderExhaustionAsync(
        string periodKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        LastToken = cancellationToken;
        Closed.Add((periodKey, nowUtc));

        if (Throws)
        {
            throw new InvalidOperationException("the ledger is unreachable");
        }

        OnClose?.Invoke();

        var first = Closed.Count(entry => entry.PeriodKey == periodKey) is 1;

        return Task.FromResult(new QuotaPeriodExhaustion(first, periodKey));
    }
}

internal sealed class FakeQuotaReservationService : IQuotaReservationService
{
    public const string PeriodKey = "2026-08";

    private readonly Func<ReceiptId, QuotaReservationResult> _answer;

    private FakeQuotaReservationService(Func<ReceiptId, QuotaReservationResult> answer) =>
        _answer = answer;

    public List<(ReceiptId ReceiptId, Guid UserId, int Pages, DateTimeOffset NowUtc)> Reservations
    {
        get;
    } = [];

    public List<(Guid ReservationId, QuotaSettlement Settlement, DateTimeOffset NowUtc)> Settlements
    {
        get;
    } = [];

    public CancellationToken LastReserveToken { get; private set; }

    public CancellationToken LastSettleToken { get; private set; }

    public Action? OnReserve { get; set; }

    public Action? OnSettle { get; set; }

    public bool SettlementThrows { get; set; }

    public static FakeQuotaReservationService Granting() =>
        new(_ => QuotaReservationResult.Reserved(Guid.NewGuid(), PeriodKey, pageCount: 1));

    public static FakeQuotaReservationService Refusing(QuotaReservationOutcome outcome) =>
        new(_ => outcome switch
        {
            QuotaReservationOutcome.GlobalQuotaExhausted =>
                QuotaReservationResult.GlobalQuotaExhausted(PeriodKey),
            QuotaReservationOutcome.UserCapReached =>
                QuotaReservationResult.UserCapReached(PeriodKey),
            QuotaReservationOutcome.Contended =>
                QuotaReservationResult.Contended(PeriodKey),
            _ => throw new ArgumentOutOfRangeException(
                nameof(outcome),
                outcome,
                "Reserved is not a refusal. Use Granting()."),
        });

    public Guid ReservationId { get; private set; }

    public Task<QuotaReservationResult> ReserveAsync(
        ReceiptId receiptId,
        Guid userId,
        int pages,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        Reservations.Add((receiptId, userId, pages, nowUtc));
        LastReserveToken = cancellationToken;

        OnReserve?.Invoke();

        var result = _answer(receiptId);

        ReservationId = result.ReservationId;

        return Task.FromResult(result);
    }

    public Task<bool> SettleAsync(
        Guid reservationId,
        QuotaSettlement settlement,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        LastSettleToken = cancellationToken;

        if (SettlementThrows)
        {
            Settlements.Add((reservationId, settlement, nowUtc));

            throw new InvalidOperationException("the ledger is unreachable");
        }

        Settlements.Add((reservationId, settlement, nowUtc));

        OnSettle?.Invoke();

        return Task.FromResult(Settle(reservationId, settlement));
    }

    public Dictionary<ReceiptId, ReceiptPageReservation> Ledger { get; } = [];

    public List<ReceiptId> LookedUp { get; } = [];

    public CancellationToken LastLookupToken { get; private set; }

    public Guid Hold(ReceiptId receiptId, QuotaReservationStatus status)
    {
        var reservation = new ReceiptPageReservation(Guid.NewGuid(), status);

        Ledger[receiptId] = reservation;

        return reservation.Id;
    }

    public Task<ReceiptPageReservation?> FindLatestForReceiptAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default)
    {
        LookedUp.Add(receiptId);
        LastLookupToken = cancellationToken;

        return Task.FromResult(Ledger.GetValueOrDefault(receiptId));
    }

    private bool Settle(Guid reservationId, QuotaSettlement settlement)
    {
        var held = Ledger
            .Where(row => row.Value.Id == reservationId)
            .Select(row => (ReceiptId?)row.Key)
            .FirstOrDefault();

        if (held is not { } receiptId)
        {
            return true;
        }

        if (!Ledger[receiptId].IsOutstanding)
        {
            return false;
        }

        Ledger[receiptId] = Ledger[receiptId] with
        {
            Status = settlement switch
            {
                QuotaSettlement.Completed => QuotaReservationStatus.Completed,
                QuotaSettlement.Released => QuotaReservationStatus.Released,
                _ => QuotaReservationStatus.Uncertain,
            },
        };

        return true;
    }
}
