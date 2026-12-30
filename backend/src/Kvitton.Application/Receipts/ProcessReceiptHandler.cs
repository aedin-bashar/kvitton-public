using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Application.Quotas;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

internal sealed class ProcessReceiptHandler
    : IRequestHandler<ProcessReceipt, Result<ReceiptProcessingResult>>
{
    private const int PagesPerReceipt = 1;

    private const string MissingImageErrorCode = "kvitton.image_missing";

    private const int ParkBatchSize = 100;

    private readonly IReceiptRepository _receipts;
    private readonly IReceiptImageStore _images;
    private readonly IReceiptAnalyzer _analyzer;
    private readonly IQuotaReservationService _quota;
    private readonly IQuotaPeriodExhaustionService _exhaustion;
    private readonly IQuotaPeriodCalculator _calendar;
    private readonly IReceiptProcessingAttemptStore _attempts;
    private readonly IMerchantDirectory _merchants;
    private readonly ICategoryClassifier _categories;
    private readonly IFuzzyDuplicateDetector _duplicates;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public ProcessReceiptHandler(
        IReceiptRepository receipts,
        IReceiptImageStore images,
        IReceiptAnalyzer analyzer,
        IQuotaReservationService quota,
        IQuotaPeriodExhaustionService exhaustion,
        IQuotaPeriodCalculator calendar,
        IReceiptProcessingAttemptStore attempts,
        IMerchantDirectory merchants,
        ICategoryClassifier categories,
        IFuzzyDuplicateDetector duplicates,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(analyzer);
        ArgumentNullException.ThrowIfNull(quota);
        ArgumentNullException.ThrowIfNull(exhaustion);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(attempts);
        ArgumentNullException.ThrowIfNull(merchants);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(duplicates);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _images = images;
        _analyzer = analyzer;
        _quota = quota;
        _exhaustion = exhaustion;
        _calendar = calendar;
        _attempts = attempts;
        _merchants = merchants;
        _categories = categories;
        _duplicates = duplicates;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<Result<ReceiptProcessingResult>> HandleAsync(
        ProcessReceipt request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var receipt = await _receipts
            .FindAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (receipt is null)
        {
            return ReceiptErrors.NotFound;
        }

        if (receipt.Status is not ReceiptStatus.Queued)
        {
            return ReceiptProcessingResult.NotProcessable(receipt.Status);
        }

        var reservation = await _quota
            .ReserveAsync(
                receipt.Id,
                receipt.UserId,
                PagesPerReceipt,
                _clock.UtcNow,
                cancellationToken)
            .ConfigureAwait(false);

        if (!reservation.IsReserved)
        {
            return await RefuseAsync(receipt, reservation.Outcome, cancellationToken)
                .ConfigureAwait(false);
        }

        return await ReadAsync(receipt, reservation, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<ReceiptProcessingResult>> RefuseAsync(
        Receipt receipt,
        QuotaReservationOutcome outcome,
        CancellationToken cancellationToken)
    {
        if (outcome is QuotaReservationOutcome.Contended)
        {
            return ReceiptProcessingResult.Contended();
        }

        var reason = outcome switch
        {
            QuotaReservationOutcome.GlobalQuotaExhausted =>
                ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
            QuotaReservationOutcome.UserCapReached =>
                ReceiptWaitingReason.UserMonthlyCapReached,
            _ => throw new InvalidOperationException(
                $"A reservation that was not made answered {outcome}, which is neither a refusal "
                + "nor a conflict."),
        };

        var now = _clock.UtcNow;

        return await WaitAsync(receipt, reason, now, _calendar.NextRenewalAtUtc(now), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Result<ReceiptProcessingResult>> ReadAsync(
        Receipt receipt,
        QuotaReservationResult reservation,
        CancellationToken cancellationToken)
    {
        var providerWasReached = false;

        try
        {
            var startedAtUtc = _clock.UtcNow;

            receipt.BeginProcessing(startedAtUtc);

            await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            var run = new Run(
                receipt,
                reservation.ReservationId,
                reservation.PeriodKey,
                startedAtUtc,
                receipt.ProcessingAttemptCount);

            await using var image = await _images
                .OpenAsync(receipt.Id, receipt.UserId, cancellationToken)
                .ConfigureAwait(false);

            if (image is null)
            {
                return await SettleAndFailAsync(
                        run,
                        QuotaSettlement.Released,
                        ReceiptFailureReason.InternalError,
                        ProcessingAttemptOutcome.InternalError,
                        Note.Of(
                            MissingImageErrorCode,
                            "The receipt has no stored image, so there was nothing to send."),
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            var analysisRequest = new ReceiptAnalysisRequest(
                receipt.Id,
                image.Content,
                image.ContentType,
                receipt.RequestedAnalysisRevision);

            ReceiptAnalysisResult analysis;

            try
            {
                providerWasReached = true;

                analysis = await _analyzer
                    .AnalyzeAsync(analysisRequest, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return await SettleAndFailAsync(
                        run,
                        QuotaSettlement.Uncertain,
                        ReceiptFailureReason.InternalError,
                        ProcessingAttemptOutcome.InternalError,
                        Note.Of(exception),
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            return await RecordAsync(run, analysis, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            await SettleQuietlyAsync(
                    reservation.ReservationId,
                    providerWasReached ? QuotaSettlement.Uncertain : QuotaSettlement.Released,
                    cancellationToken)
                .ConfigureAwait(false);

            throw;
        }
    }

    private async Task<Result<ReceiptProcessingResult>> RecordAsync(
        Run run,
        ReceiptAnalysisResult analysis,
        CancellationToken cancellationToken)
    {
        var note = Note.Of(analysis);

        switch (analysis.Outcome)
        {
            case ReceiptAnalysisOutcome.Succeeded:
                if (run.Receipt.RequestedAnalysisRevision > 0
                    && (analysis.Extraction?.AnalysisRevision ?? 0) < run.Receipt.RequestedAnalysisRevision)
                {
                    return await SettleAndFailAsync(run, QuotaSettlement.Completed,
                        ReceiptFailureReason.ProviderError, ProcessingAttemptOutcome.ProviderError,
                        Note.Of("receipt.analysis_revision_mismatch",
                            "The analyzer did not provide the requested extraction revision."), cancellationToken)
                        .ConfigureAwait(false);
                }

                return await SettleAndExtractAsync(run, analysis.Extraction, note, cancellationToken)
                    .ConfigureAwait(false);

            case ReceiptAnalysisOutcome.QuotaExhausted:
                return await CloseTheMonthAndWaitAsync(run, note, cancellationToken)
                    .ConfigureAwait(false);

            case ReceiptAnalysisOutcome.Throttled:
                return await SettleAndWaitAsync(
                        run,
                        QuotaSettlement.Released,
                        ReceiptWaitingReason.ProviderUnavailable,
                        ProcessingAttemptOutcome.Throttled,
                        note,
                        knownRetryDate: false,
                        cancellationToken)
                    .ConfigureAwait(false);

            case ReceiptAnalysisOutcome.Unreadable:
                return await SettleAndFailAsync(
                        run,
                        QuotaSettlement.Completed,
                        ReceiptFailureReason.UnreadableImage,
                        ProcessingAttemptOutcome.Unreadable,
                        note,
                        cancellationToken)
                    .ConfigureAwait(false);

            default:
                return await SettleAndFailAsync(
                        run,
                        QuotaSettlement.Uncertain,
                        ReceiptFailureReason.ProviderError,
                        ProcessingAttemptOutcome.ProviderError,
                        note,
                        cancellationToken)
                    .ConfigureAwait(false);
        }
    }

    private async Task<Result<ReceiptProcessingResult>> SettleAndExtractAsync(
        Run run,
        ExtractedReceipt? extraction,
        Note note,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await _quota
            .SettleAsync(run.ReservationId, QuotaSettlement.Completed, now, cancellationToken)
            .ConfigureAwait(false);

        if (extraction is not null)
        {
            run.Receipt.RecordExtraction(ReceiptReadings.From(extraction), now);
            run.Receipt.RecordAnalysisMetadata(extraction.AnalysisRevision, extraction.HasAnalysisWarnings, now);

            Merchant? merchant = null;

            if (run.Receipt.Merchant is { WasUserCorrected: false } merchantName)
            {
                merchant = await _merchants
                    .ResolveAsync(
                        merchantName.Value,
                        extraction.MerchantAddress,
                        now,
                        cancellationToken)
                    .ConfigureAwait(false);

                run.Receipt.FileUnder(merchant, now);
            }

            await _categories
                .ClassifyAsync(run.Receipt, merchant, now, cancellationToken)
                .ConfigureAwait(false);

            await _duplicates
                .DetectAsync(run.Receipt, now, cancellationToken)
                .ConfigureAwait(false);
        }

        run.Receipt.CompleteExtraction(now);

        RecordAttempt(run, ProcessingAttemptOutcome.Succeeded, now, note);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ReceiptProcessingResult.Extracted();
    }

    private async Task<Result<ReceiptProcessingResult>> SettleAndWaitAsync(
        Run run,
        QuotaSettlement settlement,
        ReceiptWaitingReason reason,
        ProcessingAttemptOutcome outcome,
        Note note,
        bool knownRetryDate,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await _quota
            .SettleAsync(run.ReservationId, settlement, now, cancellationToken)
            .ConfigureAwait(false);

        RecordAttempt(run, outcome, now, note);

        return await WaitAsync(
                run.Receipt,
                reason,
                now,
                knownRetryDate ? _calendar.NextRenewalAtUtc(now) : null,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Result<ReceiptProcessingResult>> CloseTheMonthAndWaitAsync(
        Run run,
        Note note,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await _exhaustion
            .RecordProviderExhaustionAsync(run.PeriodKey, now, cancellationToken)
            .ConfigureAwait(false);

        await _quota
            .SettleAsync(run.ReservationId, QuotaSettlement.Released, now, cancellationToken)
            .ConfigureAwait(false);

        RecordAttempt(run, ProcessingAttemptOutcome.QuotaExhausted, now, note);

        var retryAtUtc = _calendar.NextRenewalAtUtc(now);

        await WaitAsync(
                run.Receipt,
                ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                now,
                retryAtUtc,
                cancellationToken)
            .ConfigureAwait(false);

        var parked = await ParkTheQueueAsync(now, retryAtUtc, cancellationToken)
            .ConfigureAwait(false);

        return ReceiptProcessingResult.Waiting(
            ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
            parked);
    }

    private async Task<int> ParkTheQueueAsync(
        DateTimeOffset nowUtc,
        DateTimeOffset retryAtUtc,
        CancellationToken cancellationToken)
    {
        var parked = 0;

        while (true)
        {
            var queued = await _receipts
                .FindQueuedAsync(ParkBatchSize, cancellationToken)
                .ConfigureAwait(false);

            if (queued.Count is 0)
            {
                return parked;
            }

            foreach (var receipt in queued)
            {
                receipt.WaitForQuota(
                    ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                    nowUtc,
                    retryAtUtc);
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            parked += queued.Count;

            if (queued.Count < ParkBatchSize)
            {
                return parked;
            }
        }
    }

    private async Task<Result<ReceiptProcessingResult>> SettleAndFailAsync(
        Run run,
        QuotaSettlement settlement,
        ReceiptFailureReason reason,
        ProcessingAttemptOutcome outcome,
        Note note,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await _quota
            .SettleAsync(run.ReservationId, settlement, now, cancellationToken)
            .ConfigureAwait(false);

        run.Receipt.Fail(reason, now);

        RecordAttempt(run, outcome, now, note);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ReceiptProcessingResult.Failed(reason);
    }

    private void RecordAttempt(
        Run run,
        ProcessingAttemptOutcome outcome,
        DateTimeOffset finishedAtUtc,
        Note note) =>
        _attempts.Add(NewProcessingAttempt.Ended(
            run.Receipt.Id,
            run.AttemptNumber,
            outcome,
            run.StartedAtUtc,
            finishedAtUtc,
            run.ReservationId,
            note.ProviderOperationId,
            note.ErrorCode,
            note.ErrorDetail));

    private async Task<Result<ReceiptProcessingResult>> WaitAsync(
        Receipt receipt,
        ReceiptWaitingReason reason,
        DateTimeOffset nowUtc,
        DateTimeOffset? nextAutomaticRetryAtUtc,
        CancellationToken cancellationToken)
    {
        receipt.WaitForQuota(reason, nowUtc, nextAutomaticRetryAtUtc);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ReceiptProcessingResult.Waiting(reason);
    }

    private async Task SettleQuietlyAsync(
        Guid reservationId,
        QuotaSettlement settlement,
        CancellationToken cancellationToken)
    {
        try
        {
            await _quota
                .SettleAsync(reservationId, settlement, _clock.UtcNow, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
        }
    }

    private sealed record Run(
        Receipt Receipt,
        Guid ReservationId,
        string PeriodKey,
        DateTimeOffset StartedAtUtc,
        int AttemptNumber);

    private readonly record struct Note(
        string? ProviderOperationId,
        string? ErrorCode,
        string? ErrorDetail)
    {
        public static Note Of(ReceiptAnalysisResult analysis) =>
            new(analysis.ProviderOperationId, analysis.ErrorCode, analysis.ErrorDetail);

        public static Note Of(Exception exception) =>
            new(ProviderOperationId: null, exception.GetType().Name, exception.Message);

        public static Note Of(string errorCode, string errorDetail) =>
            new(ProviderOperationId: null, errorCode, errorDetail);
    }
}
