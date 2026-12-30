using FluentValidation;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;
using Kvitton.Application.Tests.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Quotas;

public class QuotaPeriodRenewalBehaviourTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 8, 7, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_marked_request_is_checked_before_its_handler_runs()
    {
        var world = new World();

        var result = await world.SendAsync(new Marked()).ConfigureAwait(true);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, world.MarkedHandler.Calls);
        Assert.Single(world.Renewal.Checks);
    }

    [Fact]
    public async Task An_unmarked_request_is_not_checked()
    {
        var world = new World();

        var result = await world.SendAsync(new Unmarked()).ConfigureAwait(true);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, world.UnmarkedHandler.Calls);
        Assert.Empty(world.Renewal.Checks);
    }

    [Fact]
    public async Task The_check_is_made_with_the_clocks_instant()
    {
        var world = new World();

        await world.SendAsync(new Marked()).ConfigureAwait(true);

        Assert.Equal(Now, Assert.Single(world.Renewal.Checks));
    }

    [Fact]
    public async Task The_check_carries_the_requests_cancellation_token()
    {
        using var cancellation = new CancellationTokenSource();

        var world = new World();

        await world.SendAsync(new Marked(), cancellation.Token).ConfigureAwait(true);

        Assert.Equal(cancellation.Token, Assert.Single(world.Renewal.Tokens));
    }

    [Fact]
    public async Task A_check_that_fails_stops_the_request()
    {
        var world = new World();

        world.Renewal.Fails = new InvalidOperationException("the ledger is unreachable");

        var thrown = await Assert
            .ThrowsAsync<InvalidOperationException>(() => world.SendAsync(new Marked()))
            .ConfigureAwait(true);

        Assert.Equal("the ledger is unreachable", thrown.Message);
        Assert.Equal(0, world.MarkedHandler.Calls);
    }

    [Fact]
    public async Task A_request_refused_by_validation_is_never_checked()
    {
        var world = new World(refuseMarked: true);

        var result = await world.SendAsync(new Marked()).ConfigureAwait(true);

        Assert.True(result.IsFailure);
        Assert.Empty(world.Renewal.Checks);
        Assert.Equal(0, world.MarkedHandler.Calls);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World(bool refuseMarked = false)
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IQuotaPeriodRenewalService>(Renewal);
            services.AddSingleton<IClock>(Clock);

            services.AddSingleton<IRequestHandler<Marked, Result<string>>>(MarkedHandler);
            services.AddSingleton<IRequestHandler<Unmarked, Result<string>>>(UnmarkedHandler);

            if (refuseMarked)
            {
                services.AddScoped<IValidator<Marked>, RefusingMarkedValidator>();
            }

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeQuotaPeriodRenewalService Renewal { get; } = new();

        public FakeClock Clock { get; } = new(Now);

        public Answering<Marked> MarkedHandler { get; } = new();

        public Answering<Unmarked> UnmarkedHandler { get; } = new();

        public async Task<Result<string>> SendAsync<TRequest>(
            TRequest request,
            CancellationToken cancellationToken = default)
            where TRequest : IRequest<Result<string>>
        {
            using var scope = _provider.CreateScope();

            return await scope.ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(request, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
