using Kvitton.Application.Admin;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Infrastructure.Quotas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public sealed class WaitingReceiptScheduler : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly BackgroundProcessingOptions _processing;
    private readonly ReceiptAnalysisQuotaOptions _quota;
    private readonly IWorkerHeartbeatRegistry _heartbeats;
    private readonly ILogger<WaitingReceiptScheduler> _logger;

    public WaitingReceiptScheduler(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> processing,
        IOptions<ReceiptAnalysisQuotaOptions> quota,
        IWorkerHeartbeatRegistry heartbeats,
        ILogger<WaitingReceiptScheduler> logger)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(processing);
        ArgumentNullException.ThrowIfNull(quota);
        ArgumentNullException.ThrowIfNull(heartbeats);
        ArgumentNullException.ThrowIfNull(logger);

        _scopes = scopes;
        _processing = processing.Value;
        _quota = quota.Value;
        _heartbeats = heartbeats;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_processing.Enabled)
        {
            _logger.LogWarning(
                "Receipt processing is disabled by configuration ({Section}:{Key}). "
                + "Receipts waiting for quota will not be requeued.",
                BackgroundProcessingOptions.SectionName,
                nameof(BackgroundProcessingOptions.Enabled));

            return;
        }

        var interval = TimeSpan.FromMinutes(_quota.RetryCheckIntervalMinutes);

        _logger.LogInformation(
            "Waiting receipt scheduler started, checking every {IntervalMinutes} minute(s).",
            _quota.RetryCheckIntervalMinutes);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RequeueAsync(stoppingToken).ConfigureAwait(false);
                _heartbeats.Record(WorkerNames.WaitingReceiptScheduler, succeeded: true);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "A waiting receipt pass failed. Retrying next tick.");
                _heartbeats.Record(WorkerNames.WaitingReceiptScheduler, succeeded: false);
            }

            await Task.Yield();

            try
            {
                await Task.Delay(interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Waiting receipt scheduler stopped.");
    }

    private async Task RequeueAsync(CancellationToken stoppingToken)
    {
        await using var scope = _scopes.CreateAsyncScope();

        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        var result = await dispatcher
            .SendAsync(new RequeueWaitingReceipts(), stoppingToken)
            .ConfigureAwait(false);

        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Requeueing waiting receipts failed with {ErrorCode}.",
                result.Error.Code);

            return;
        }

        var moved = result.Value.Count;

        if (moved is 0)
        {
            _logger.LogDebug("No waiting receipts were due.");

            return;
        }

        _logger.LogInformation("{Count} waiting receipt(s) were returned to the queue.", moved);
    }
}
