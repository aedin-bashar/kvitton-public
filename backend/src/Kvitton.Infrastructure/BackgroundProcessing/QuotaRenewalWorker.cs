using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Quotas;
using Kvitton.Infrastructure.Quotas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public sealed class QuotaRenewalWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly BackgroundProcessingOptions _processing;
    private readonly ReceiptAnalysisQuotaOptions _quota;
    private readonly IWorkerHeartbeatRegistry _heartbeats;
    private readonly ILogger<QuotaRenewalWorker> _logger;

    public QuotaRenewalWorker(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> processing,
        IOptions<ReceiptAnalysisQuotaOptions> quota,
        IWorkerHeartbeatRegistry heartbeats,
        ILogger<QuotaRenewalWorker> logger)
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
            _logger.LogInformation(
                "Receipt processing is disabled by configuration ({Section}:{Key}). "
                + "Quota periods will be opened by the first reservation of each month instead.",
                BackgroundProcessingOptions.SectionName,
                nameof(BackgroundProcessingOptions.Enabled));

            return;
        }

        var interval = TimeSpan.FromMinutes(_quota.RetryCheckIntervalMinutes);

        _logger.LogInformation(
            "Quota renewal worker started, checking every {IntervalMinutes} minute(s).",
            _quota.RetryCheckIntervalMinutes);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RenewAsync(stoppingToken).ConfigureAwait(false);
                _heartbeats.Record(WorkerNames.QuotaRenewal, succeeded: true);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "A quota renewal pass failed. Retrying next tick.");
                _heartbeats.Record(WorkerNames.QuotaRenewal, succeeded: false);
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

        _logger.LogInformation("Quota renewal worker stopped.");
    }

    private async Task RenewAsync(CancellationToken stoppingToken)
    {
        await using var scope = _scopes.CreateAsyncScope();

        var renewal = scope.ServiceProvider.GetRequiredService<IQuotaPeriodRenewalService>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        var result = await renewal
            .EnsureCurrentPeriodAsync(clock.UtcNow, stoppingToken)
            .ConfigureAwait(false);

        if (result.WasOpened)
        {
            _logger.LogInformation(
                "Quota period {PeriodKey} was opened by the renewal worker.",
                result.PeriodKey);

            return;
        }

        _logger.LogDebug("Quota period {PeriodKey} is already open.", result.PeriodKey);
    }
}
