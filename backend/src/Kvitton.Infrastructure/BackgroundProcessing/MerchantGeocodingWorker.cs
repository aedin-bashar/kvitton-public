using Kvitton.Application.Admin;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Infrastructure.Geocoding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public sealed class MerchantGeocodingWorker : BackgroundService
{
    internal static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopes;
    private readonly BackgroundProcessingOptions _processing;
    private readonly GeocodingOptions _geocoding;
    private readonly IWorkerHeartbeatRegistry _heartbeats;
    private readonly MerchantGeocodingSignal _signal;
    private readonly ILogger<MerchantGeocodingWorker> _logger;
    private readonly TimeSpan _interval;

    public MerchantGeocodingWorker(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> processing,
        IOptions<GeocodingOptions> geocoding,
        IWorkerHeartbeatRegistry heartbeats,
        MerchantGeocodingSignal signal,
        ILogger<MerchantGeocodingWorker> logger)
        : this(scopes, processing, geocoding, heartbeats, signal, logger, DefaultInterval)
    {
    }

    internal MerchantGeocodingWorker(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> processing,
        IOptions<GeocodingOptions> geocoding,
        IWorkerHeartbeatRegistry heartbeats,
        MerchantGeocodingSignal signal,
        ILogger<MerchantGeocodingWorker> logger,
        TimeSpan interval)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(processing);
        ArgumentNullException.ThrowIfNull(geocoding);
        ArgumentNullException.ThrowIfNull(heartbeats);
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(logger);

        _scopes = scopes;
        _processing = processing.Value;
        _geocoding = geocoding.Value;
        _heartbeats = heartbeats;
        _signal = signal;
        _logger = logger;
        _interval = interval;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_processing.Enabled)
        {
            _logger.LogWarning(
                "Background processing is disabled by configuration ({Section}:{Key}). "
                + "Merchants will not be geocoded.",
                BackgroundProcessingOptions.SectionName,
                nameof(BackgroundProcessingOptions.Enabled));

            return;
        }

        if (!_geocoding.Enabled)
        {
            _logger.LogWarning(
                "Geocoding is disabled by configuration ({Section}:{Key}). "
                + "Merchants will not be geocoded.",
                GeocodingOptions.SectionName,
                nameof(GeocodingOptions.Enabled));

            return;
        }

        _logger.LogInformation(
            "Merchant geocoding worker started, checking after each read receipt and every {IntervalMinutes} minute(s).",
            _interval.TotalMinutes);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await GeocodeAsync(stoppingToken).ConfigureAwait(false);
                _heartbeats.Record(WorkerNames.MerchantGeocoding, succeeded: true);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "A merchant geocoding pass failed. Retrying next tick.");
                _heartbeats.Record(WorkerNames.MerchantGeocoding, succeeded: false);
            }

            try
            {
                await _signal.WaitAsync(_interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Merchant geocoding worker stopped.");
    }

    private async Task GeocodeAsync(CancellationToken stoppingToken)
    {
        await using var scope = _scopes.CreateAsyncScope();

        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        var result = await dispatcher
            .SendAsync(new GeocodePendingMerchants(), stoppingToken)
            .ConfigureAwait(false);

        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Geocoding pending merchants failed with {ErrorCode}.",
                result.Error.Code);

            return;
        }

        var geocoded = result.Value;

        if (geocoded.Count is 0)
        {
            _logger.LogDebug("No merchants were due for geocoding.");

            return;
        }

        _logger.LogInformation(
            "Geocoded {Count} merchant(s): {SucceededCount} placed, {NotFoundCount} not found, "
            + "{FailedCount} failed.",
            geocoded.Count,
            geocoded.Succeeded,
            geocoded.NotFound,
            geocoded.Failed);
    }
}
