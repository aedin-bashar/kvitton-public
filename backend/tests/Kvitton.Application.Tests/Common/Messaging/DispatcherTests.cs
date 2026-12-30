using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Common.Messaging;

public class DispatcherTests
{
    [Fact]
    public async Task A_request_reaches_its_handler()
    {
        var handler = new EchoHandler();
        await using var provider = Provider(services =>
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(handler));

        var result = await Dispatcher(provider).SendAsync(new Echo("hej"));

        Assert.Equal("HEJ", result.Value);
        Assert.Equal(new Echo("hej"), Assert.Single(handler.Calls));
    }

    [Fact]
    public async Task So_does_a_request_that_answers_without_a_value()
    {
        var handler = new NudgeHandler();
        await using var provider = Provider(services =>
            services.AddSingleton<IRequestHandler<Nudge, Result>>(handler));

        var result = await Dispatcher(provider).SendAsync(new Nudge(3));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task The_cached_executor_serves_the_second_send_too()
    {
        var handler = new EchoHandler();
        await using var provider = Provider(services =>
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(handler));

        var dispatcher = Dispatcher(provider);

        await dispatcher.SendAsync(new Echo("ett"));
        var second = await dispatcher.SendAsync(new Echo("två"));

        Assert.Equal("TVÅ", second.Value);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task A_request_that_answers_two_ways_reaches_the_right_handler_for_each()
    {
        var plain = new TwoFacedPlainHandler();
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<TwoFaced, Result>>(plain);
            services.AddSingleton<IRequestHandler<TwoFaced, Result<string>>>(
                new TwoFacedValueHandler());
        });

        var dispatcher = Dispatcher(provider);

        await dispatcher.SendAsync((IRequest<Result>)new TwoFaced());
        var valued = await dispatcher.SendAsync((IRequest<Result<string>>)new TwoFaced());

        Assert.Equal(1, plain.Calls);
        Assert.Equal("två", valued.Value);
    }

    [Fact]
    public async Task A_request_with_no_handler_is_a_composition_error()
    {
        await using var provider = Provider(_ => { });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Dispatcher(provider).SendAsync(new Echo("hej")));
    }

    [Fact]
    public async Task Sending_nothing_is_rejected()
    {
        await using var provider = Provider(_ => { });

        var failure = await Assert.ThrowsAsync<ArgumentNullException>(
            () => Dispatcher(provider).SendAsync<Result<string>>(null!));

        Assert.Equal("request", failure.ParamName);
    }

    [Fact]
    public async Task Behaviours_run_outermost_first_in_registration_order()
    {
        var trace = new List<string>();
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(new EchoHandler());
            services.AddSingleton<IPipelineBehaviour<Echo, Result<string>>>(
                new TracingBehaviour("first", trace));
            services.AddSingleton<IPipelineBehaviour<Echo, Result<string>>>(
                new TracingBehaviour("second", trace));
        });

        await Dispatcher(provider).SendAsync(new Echo("hej"));

        Assert.Equal(
            new[] { "first:in", "second:in", "second:out", "first:out" },
            trace);
    }

    [Fact]
    public async Task A_behaviour_that_refuses_stops_the_handler()
    {
        var handler = new EchoHandler();
        var refusal = Error.From("receipt.file_too_large");

        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(handler);
            services.AddSingleton<IPipelineBehaviour<Echo, Result<string>>>(
                new RefusingBehaviour(refusal));
        });

        var result = await Dispatcher(provider).SendAsync(new Echo("hej"));

        Assert.Equal(refusal, result.Error);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task A_behaviour_only_wraps_the_request_it_was_registered_for()
    {
        var nudges = new NudgeHandler();

        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Nudge, Result>>(nudges);
            services.AddSingleton<IPipelineBehaviour<Echo, Result<string>>>(
                new RefusingBehaviour(Error.From("receipt.file_too_large")));
        });

        var result = await Dispatcher(provider).SendAsync(new Nudge(1));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, nudges.Calls);
    }

    [Fact]
    public async Task The_cancellation_token_reaches_the_handler()
    {
        var handler = new EchoHandler();
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(handler);
            services.AddSingleton<IPipelineBehaviour<Echo, Result<string>>>(
                new TracingBehaviour("only", []));
        });

        using var cancellation = new CancellationTokenSource();

        await Dispatcher(provider).SendAsync(new Echo("hej"), cancellation.Token);

        Assert.Equal(cancellation.Token, handler.LastToken);
    }

    [Fact]
    public async Task Each_scope_gets_its_own_handler()
    {
        await using var provider = Provider(services =>
            services.AddScoped<IRequestHandler<Echo, Result<string>>, EchoHandler>());

        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();

        await first.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(new Echo("a"));
        await second.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(new Echo("b"));

        var handlerInFirst = (EchoHandler)first.ServiceProvider
            .GetRequiredService<IRequestHandler<Echo, Result<string>>>();

        Assert.Equal(new Echo("a"), Assert.Single(handlerInFirst.Calls));
    }

    private static ServiceProvider Provider(Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();
        register(services);

        return services.BuildServiceProvider(validateScopes: true);
    }

    private static IDispatcher Dispatcher(IServiceProvider provider) =>
        provider.CreateScope().ServiceProvider.GetRequiredService<IDispatcher>();
}
