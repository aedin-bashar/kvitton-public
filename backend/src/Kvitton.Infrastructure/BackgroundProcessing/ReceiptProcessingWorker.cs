using Kvitton.Application.Admin;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public sealed class ReceiptProcessingWorker : BackgroundService
{
    private readonly CancellationTokenSource _abortDispatch = new();
    private DateTimeOffset _nextReanalysisScan;
    private readonly IServiceScopeFactory _scopes;
    private readonly BackgroundProcessingOptions _options;
    private readonly IWorkerHeartbeatRegistry _heartbeats;
    private readonly MerchantGeocodingSignal _geocoding;
    private readonly ILogger<ReceiptProcessingWorker> _logger;

    public ReceiptProcessingWorker(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> options,
        IWorkerHeartbeatRegistry heartbeats,
        MerchantGeocodingSignal geocoding,
        ILogger<ReceiptProcessingWorker> logger)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(heartbeats);
        ArgumentNullException.ThrowIfNull(geocoding);
        ArgumentNullException.ThrowIfNull(logger);

        _scopes = scopes;
        _options = options.Value;
        _heartbeats = heartbeats;
        _geocoding = geocoding;
        _logger = logger;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // BackgroundService stops polling immediately. Only the host's deadline should
        // interrupt a dispatch that may already have reserved a page and sent the image.
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested)
        {
            await _abortDispatch.CancelAsync().ConfigureAwait(false);
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        if (!_abortDispatch.IsCancellationRequested)
        {
            _abortDispatch.Cancel();
        }
        _abortDispatch.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogWarning(
                "Receipt processing is disabled by configuration ({Section}:{Key}). "
                + "Uploaded receipts will stay queued.",
                BackgroundProcessingOptions.SectionName,
                nameof(BackgroundProcessingOptions.Enabled));

            return;
        }

        var poll = TimeSpan.FromSeconds(_options.ProcessingPollSeconds);

        _logger.LogInformation(
            "Receipt processing worker started, polling every {PollSeconds}s.",
            _options.ProcessingPollSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (!stoppingToken.IsCancellationRequested
                    && await ProcessOneAsync(stoppingToken).ConfigureAwait(false))
                {
                }

                _heartbeats.Record(WorkerNames.ReceiptProcessing, succeeded: true);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "A receipt processing pass failed. Retrying next tick.");
                _heartbeats.Record(WorkerNames.ReceiptProcessing, succeeded: false);
            }

            try
            {
                await Task.Delay(poll, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Receipt processing worker stopped.");
    }

    private async Task<bool> ProcessOneAsync(CancellationToken stoppingToken)
    {
        await using var scope = _scopes.CreateAsyncScope();

        var receipts = scope.ServiceProvider.GetRequiredService<IReceiptRepository>();

        var next = await receipts.FindNextQueuedAsync(stoppingToken).ConfigureAwait(false);
        stoppingToken.ThrowIfCancellationRequested();

        if (next is null)
        {
            return await QueueImprovementAsync(scope.ServiceProvider, stoppingToken).ConfigureAwait(false);
        }

        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        var result = await dispatcher
            .SendAsync(new ProcessReceipt(next.UserId, next.Id), _abortDispatch.Token)
            .ConfigureAwait(false);

        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Processing {ReceiptId} failed with {ErrorCode}.",
                next.Id,
                result.Error.Code);

            return false;
        }

        return Record(next, result.Value);
    }

    private async Task<bool> QueueImprovementAsync(IServiceProvider services, CancellationToken token)
    {
        if (services.GetService<ReceiptReanalysisAvailability>()?.Enabled != true
            || DateTimeOffset.UtcNow < _nextReanalysisScan)
        {
            return false;
        }

        _nextReanalysisScan = DateTimeOffset.UtcNow.AddMinutes(1);
        var candidate = await SqlReceiptRepository.FindReanalysisCandidateAsync(
            services.GetRequiredService<KvittonDbContext>(), token).ConfigureAwait(false);
        if (candidate is null
            || services.GetRequiredService<IReceiptAnalyzer>() is not DocumentAIReceiptAnalyzer analyzer
            || !await analyzer.SupportsRevisionAsync(ReceiptReanalysis.CurrentRevision, token).ConfigureAwait(false))
        {
            return false;
        }

        // Reload under the owner and recheck protection after the network round trip.
        var result = await services.GetRequiredService<IDispatcher>()
            .SendAsync(new ReanalyzeReceipt(candidate.UserId, candidate.Id, Automatic: true), token)
            .ConfigureAwait(false);
        return result.IsSuccess;
    }

    private bool Record(QueuedReceipt receipt, ReceiptProcessingResult result)
    {
        switch (result.Outcome)
        {
            case ReceiptProcessingOutcome.Extracted:
                _logger.LogInformation("Receipt {ReceiptId} was read and needs review.", receipt.Id);
                _geocoding.Request();

                return true;

            case ReceiptProcessingOutcome.Failed:
                _logger.LogWarning(
                    "Receipt {ReceiptId} failed with {FailureReason}.",
                    receipt.Id,
                    result.FailureReason);

                return true;

            case ReceiptProcessingOutcome.NotProcessable:
                _logger.LogDebug(
                    "Receipt {ReceiptId} was already {Status}. Skipping.",
                    receipt.Id,
                    result.Status);

                return true;

            case ReceiptProcessingOutcome.Waiting:
                return Parked(receipt, result);

            default:
                _logger.LogInformation(
                    "The quota ledger was contended while processing {ReceiptId}. "
                    + "Retrying next tick.",
                    receipt.Id);

                return false;
        }
    }

    private bool Parked(QueuedReceipt receipt, ReceiptProcessingResult result)
    {
        var reason = result.WaitingReason;
        var drains = reason is ReceiptWaitingReason.UserMonthlyCapReached;

        _logger.LogInformation(
            "Receipt {ReceiptId} is waiting for quota ({WaitingReason}). {Next}",
            receipt.Id,
            reason,
            drains ? "Continuing with the next receipt." : "Pausing until the next tick.");

        if (result.QueuedReceiptsParked > 0)
        {
            _logger.LogInformation(
                "The provider reported the free tier spent, so {ParkedCount} queued receipt(s) "
                + "were parked without being sent.",
                result.QueuedReceiptsParked);
        }

        return drains;
    }
}
