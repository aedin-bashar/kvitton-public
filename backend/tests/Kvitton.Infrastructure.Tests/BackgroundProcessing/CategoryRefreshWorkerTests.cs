using Kvitton.Application.Admin;
using Kvitton.Application.Categories;
using Kvitton.Infrastructure.BackgroundProcessing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.BackgroundProcessing;

public class CategoryRefreshWorkerTests
{
    [Fact]
    public async Task Disabled_processing_performs_no_maintenance()
    {
        var stub = new Stub();
        using var provider = new ServiceCollection().AddSingleton<ICategoryRefreshService>(stub).BuildServiceProvider();
        using var worker = Create(provider, enabled: false);
        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!;
        Assert.Equal(0, stub.Calls);
    }

    [Fact]
    public async Task Startup_runs_a_bounded_pass_and_shutdown_cancels_the_wait()
    {
        var stub = new Stub();
        using var provider = new ServiceCollection().AddSingleton<ICategoryRefreshService>(stub).BuildServiceProvider();
        var beats = new WorkerHeartbeatRegistry(TimeProvider.System);
        using var worker = Create(provider, beats: beats);
        await worker.StartAsync(CancellationToken.None);
        await stub.First.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(CancellationToken.None);
        Assert.Equal(1, stub.Calls); Assert.True(stub.Token.CanBeCanceled);
        Assert.True(Assert.Single(beats.Snapshot()).LastRunSucceeded);
    }

    [Fact]
    public async Task Failed_pass_retries_in_a_fresh_scope_and_records_recovery()
    {
        var scopes = new List<Guid>();
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var services = new ServiceCollection();
        services.AddScoped<ICategoryRefreshService>(_ => new ScopedStub(scopes, second));
        using var provider = services.BuildServiceProvider();
        var beats = new WorkerHeartbeatRegistry(TimeProvider.System);
        using var worker = Create(provider, beats: beats, interval: TimeSpan.FromMilliseconds(1));
        await worker.StartAsync(CancellationToken.None);
        await second.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(CancellationToken.None);
        Assert.True(scopes.Distinct().Count() >= 2);
        Assert.True(Assert.Single(beats.Snapshot()).LastRunSucceeded);
    }

    private static CategoryRefreshWorker Create(ServiceProvider provider, bool enabled = true,
        WorkerHeartbeatRegistry? beats = null, TimeSpan? interval = null) => new(
            provider.GetRequiredService<IServiceScopeFactory>(), Options.Create(new BackgroundProcessingOptions { Enabled = enabled }),
            beats ?? new WorkerHeartbeatRegistry(TimeProvider.System), NullLogger<CategoryRefreshWorker>.Instance)
        { Interval = interval ?? TimeSpan.FromSeconds(30) };

    private sealed class Stub : ICategoryRefreshService
    {
        public int Calls { get; private set; }
        public CancellationToken Token { get; private set; }
        public TaskCompletionSource First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<CategoryRefreshOutcome> RefreshBatchAsync(CancellationToken cancellationToken)
        {
            Calls++; Token = cancellationToken; First.TrySetResult();
            return Task.FromResult(new CategoryRefreshOutcome(1, 1, true));
        }
    }
    private sealed class ScopedStub(List<Guid> scopes, TaskCompletionSource second) : ICategoryRefreshService
    {
        private readonly Guid _id = Guid.NewGuid();
        public Task<CategoryRefreshOutcome> RefreshBatchAsync(CancellationToken cancellationToken)
        {
            scopes.Add(_id);
            if (scopes.Count == 1)
            {
                throw new InvalidOperationException("Transient test failure");
            }

            second.TrySetResult(); return Task.FromResult(new CategoryRefreshOutcome(1, 1, true));
        }
    }
}
