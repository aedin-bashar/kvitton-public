using Kvitton.Application.Admin;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public sealed class StuckReceiptRecoveryWorker : BackgroundService
{
    internal static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopes;
    private readonly BackgroundProcessingOptions _processing;
    private readonly IWorkerHeartbeatRegistry _heartbeats;
    private readonly ILogger<StuckReceiptRecoveryWorker> _logger;
    private readonly TimeSpan _interval;

    public StuckReceiptRecoveryWorker(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> processing,
        IWorkerHeartbeatRegistry heartbeats,
        ILogger<StuckReceiptRecoveryWorker> logger)
        : this(scopes, processing, heartbeats, logger, DefaultInterval)
    {
    }

    internal StuckReceiptRecoveryWorker(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> processing,
        IWorkerHeartbeatRegistry heartbeats,
        ILogger<StuckReceiptRecoveryWorker> logger,
        TimeSpan interval)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(processing);
        ArgumentNullException.ThrowIfNull(heartbeats);
        ArgumentNullException.ThrowIfNull(logger);

        _scopes = scopes;
        _processing = processing.Value;
        _heartbeats = heartbeats;
        _logger = logger;
        _interval = interval;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_processing.Enabled)
        {
            _logger.LogWarning(
                "Receipt processing is disabled by configuration ({Section}:{Key}). "
                + "Receipts abandoned mid-processing will not be recovered.",
                BackgroundProcessingOptions.SectionName,
                nameof(BackgroundProcessingOptions.Enabled));

            return;
        }

        var timeout = TimeSpan.FromMinutes(_processing.StuckReceiptTimeoutMinutes);

        _logger.LogInformation(
            "Stuck receipt recovery started, checking every {IntervalMinutes} minute(s) for claims "
            + "older than {TimeoutMinutes} minute(s).",
            _interval.TotalMinutes,
            _processing.StuckReceiptTimeoutMinutes);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RecoverAsync(timeout, stoppingToken).ConfigureAwait(false);
                _heartbeats.Record(WorkerNames.StuckReceiptRecovery, succeeded: true);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "A stuck receipt pass failed. Retrying next tick.");
                _heartbeats.Record(WorkerNames.StuckReceiptRecovery, succeeded: false);
            }

            try
            {
                await Task.Delay(_interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Stuck receipt recovery stopped.");
    }

    private async Task RecoverAsync(TimeSpan timeout, CancellationToken stoppingToken)
    {
        await using var scope = _scopes.CreateAsyncScope();

        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        var result = await dispatcher
            .SendAsync(new RecoverStuckReceipts(timeout), stoppingToken)
            .ConfigureAwait(false);

        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Recovering stuck receipts failed with {ErrorCode}.",
                result.Error.Code);

            return;
        }

        var (requeued, failed) = result.Value;

        if (requeued is 0 && failed is 0)
        {
            _logger.LogDebug("No receipts were stuck in processing.");

            return;
        }

        _logger.LogWarning(
            "Recovered {StuckCount} stuck receipt(s): {RequeuedCount} returned to the queue, "
            + "{FailedCount} failed with the page counted as spent.",
            requeued + failed,
            requeued,
            failed);
    }
}
