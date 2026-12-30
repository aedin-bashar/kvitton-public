using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Reminders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public sealed class WarrantyReminderWorker : BackgroundService
{
    internal static readonly TimeOnly DefaultRunAtLocal = new(8, 0);

    private readonly IServiceScopeFactory _scopes;
    private readonly BackgroundProcessingOptions _processing;
    private readonly TimeProvider _time;
    private readonly IWorkerHeartbeatRegistry _heartbeats;
    private readonly ILogger<WarrantyReminderWorker> _logger;
    private readonly TimeOnly _runAtLocal;
    private readonly Func<DateTimeOffset, TimeSpan>? _delayOverride;

    public WarrantyReminderWorker(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> processing,
        TimeProvider time,
        IWorkerHeartbeatRegistry heartbeats,
        ILogger<WarrantyReminderWorker> logger)
        : this(scopes, processing, time, heartbeats, logger, DefaultRunAtLocal, delayOverride: null)
    {
    }

    internal WarrantyReminderWorker(
        IServiceScopeFactory scopes,
        IOptions<BackgroundProcessingOptions> processing,
        TimeProvider time,
        IWorkerHeartbeatRegistry heartbeats,
        ILogger<WarrantyReminderWorker> logger,
        TimeOnly runAtLocal,
        Func<DateTimeOffset, TimeSpan>? delayOverride)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(processing);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(heartbeats);
        ArgumentNullException.ThrowIfNull(logger);

        _scopes = scopes;
        _processing = processing.Value;
        _time = time;
        _heartbeats = heartbeats;
        _logger = logger;
        _runAtLocal = runAtLocal;
        _delayOverride = delayOverride;
    }

    internal static TimeSpan DelayUntilNextRun(
        DateTimeOffset nowUtc,
        TimeOnly runAtLocal,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);

        var nowLocal = TimeZoneInfo.ConvertTime(nowUtc, zone);

        var runToday = nowLocal.Date + runAtLocal.ToTimeSpan();

        var nextLocal = nowLocal.DateTime < runToday ? runToday : runToday.AddDays(1);

        var nextUtc = new DateTimeOffset(
            DateTime.SpecifyKind(nextLocal, DateTimeKind.Unspecified),
            zone.GetUtcOffset(nextLocal));

        var delay = nextUtc - nowUtc;

        return delay < TimeSpan.Zero ? TimeSpan.Zero : delay;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_processing.Enabled)
        {
            _logger.LogWarning(
                "Background processing is disabled by configuration ({Section}:{Key}). "
                + "Expiry reminders will not be sent.",
                BackgroundProcessingOptions.SectionName,
                nameof(BackgroundProcessingOptions.Enabled));

            return;
        }

        _logger.LogInformation(
            "Warranty reminder worker started, sending daily at {RunAtLocal} local time.",
            _runAtLocal);

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = _delayOverride is null
                ? DelayUntilNextRun(_time.GetUtcNow(), _runAtLocal, _time.LocalTimeZone)
                : _delayOverride(_time.GetUtcNow());

            try
            {
                await Task.Delay(delay, _time, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                await RemindAsync(stoppingToken).ConfigureAwait(false);
                _heartbeats.Record(WorkerNames.WarrantyReminder, succeeded: true);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "An expiry reminder pass failed. Retrying tomorrow.");
                _heartbeats.Record(WorkerNames.WarrantyReminder, succeeded: false);
            }
        }

        _logger.LogInformation("Warranty reminder worker stopped.");
    }

    private async Task RemindAsync(CancellationToken stoppingToken)
    {
        await using var scope = _scopes.CreateAsyncScope();

        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(clock.UtcNow, _time.LocalTimeZone).DateTime);

        var result = await dispatcher
            .SendAsync(new SendExpiryReminders(today), stoppingToken)
            .ConfigureAwait(false);

        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Sending expiry reminders failed with {ErrorCode}.",
                result.Error.Code);

            return;
        }

        var sent = result.Value;

        if (sent.UsersNotified is 0)
        {
            _logger.LogDebug("No expiry reminders were due.");

            return;
        }

        _logger.LogInformation(
            "Sent expiry reminders to {UserCount} user(s): {WarrantyCount} warranty(ies), "
            + "{ReturnWindowCount} return window(s).",
            sent.UsersNotified,
            sent.WarrantiesIncluded,
            sent.ReturnWindowsIncluded);
    }
}
