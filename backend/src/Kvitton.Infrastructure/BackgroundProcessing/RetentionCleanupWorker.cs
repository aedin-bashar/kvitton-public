using Kvitton.Application.Admin;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public sealed class RetentionCleanupWorker : BackgroundService
{
    internal static readonly TimeSpan DefaultInterval = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopes;
    private readonly BackgroundProcessingOptions _processing;
    private readonly IWorkerHeartbeatRegistry _heartbeats;
    private readonly ILogger<RetentionCleanupWorker> _logger;
    private readonly TimeSpan _interval;

    public RetentionCleanupWorker(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> processing,
        IWorkerHeartbeatRegistry heartbeats,
        ILogger<RetentionCleanupWorker> logger)
        : this(scopes, processing, heartbeats, logger, DefaultInterval)
    {
    }

    internal RetentionCleanupWorker(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> processing,
        IWorkerHeartbeatRegistry heartbeats,
        ILogger<RetentionCleanupWorker> logger,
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
                "Background processing is disabled by configuration ({Section}:{Key}). "
                + "Receipts past the retention window will not be hard-deleted.",
                BackgroundProcessingOptions.SectionName,
                nameof(BackgroundProcessingOptions.Enabled));

            return;
        }

        _logger.LogInformation("Retention cleanup started, sweeping every {IntervalHours} hour(s).",
            _interval.TotalHours);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PurgeAsync(stoppingToken).ConfigureAwait(false);
                _heartbeats.Record(WorkerNames.RetentionCleanup, succeeded: true);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "A retention cleanup pass failed. Retrying tomorrow.");
                _heartbeats.Record(WorkerNames.RetentionCleanup, succeeded: false);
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

        _logger.LogInformation("Retention cleanup stopped.");
    }

    private async Task PurgeAsync(CancellationToken stoppingToken)
    {
        await using var scope = _scopes.CreateAsyncScope();

        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        var result = await dispatcher
            .SendAsync(new PurgeExpiredData(), stoppingToken)
            .ConfigureAwait(false);

        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Purging expired data failed with {ErrorCode}.",
                result.Error.Code);

            return;
        }

        var purged = result.Value;

        if (purged.RemovedNothing)
        {
            _logger.LogDebug("No data was past its retention window.");

            return;
        }

        _logger.LogInformation(
            "Retention cleanup removed {ReceiptCount} receipt(s) past the window and "
            + "{TokenCount} long-expired refresh token(s).",
            purged.ReceiptsErased,
            purged.RefreshTokensErased);
    }
}
