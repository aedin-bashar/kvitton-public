using Kvitton.Application.Admin;
using Kvitton.Application.Categories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public sealed class CategoryRefreshWorker(
    IServiceScopeFactory scopes,
    IOptions<BackgroundProcessingOptions> options,
    IWorkerHeartbeatRegistry heartbeats,
    ILogger<CategoryRefreshWorker> logger) : BackgroundService
{
    internal TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<ICategoryRefreshService>()
                    .RefreshBatchAsync(stoppingToken).ConfigureAwait(false);
                heartbeats.Record(WorkerNames.CategoryRefresh, result.Committed);
                if (result.Attempted > 0)
                {
                    logger.LogInformation("Category refresh attempted {Attempted} receipts; improved {Updated}.", result.Attempted, result.Updated);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                heartbeats.Record(WorkerNames.CategoryRefresh, false);
                logger.LogError(exception, "Category refresh failed; retrying in a fresh scope.");
            }
            try { await Task.Delay(Interval, stoppingToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
