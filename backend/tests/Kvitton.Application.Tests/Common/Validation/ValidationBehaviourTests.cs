using FluentValidation;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Tests.Common.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Common.Validation;

public class ValidationBehaviourTests
{
    [Fact]
    public async Task A_valid_request_reaches_the_handler()
    {
        var handler = new EchoHandler();
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(handler);
            services.AddScoped<IValidator<Echo>, EchoValidator>();
        });

        var result = await Dispatcher(provider).SendAsync(new Echo("hej"));

        Assert.Equal("HEJ", result.Value);
        Assert.Single(handler.Calls);
    }

    [Fact]
    public async Task An_invalid_request_is_refused_and_never_reaches_the_handler()
    {
        var handler = new EchoHandler();
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(handler);
            services.AddScoped<IValidator<Echo>, EchoValidator>();
        });

        var result = await Dispatcher(provider).SendAsync(new Echo(string.Empty));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task The_refusal_carries_spec_17_6s_code()
    {
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(new EchoHandler());
            services.AddScoped<IValidator<Echo>, EchoValidator>();
        });

        var result = await Dispatcher(provider).SendAsync(new Echo(string.Empty));

        Assert.Equal("validation.failed", result.Error.Code);
    }

    [Fact]
    public async Task A_request_that_answers_without_a_value_is_refused_the_same_way()
    {
        var handler = new NudgeHandler();
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Nudge, Result>>(handler);
            services.AddScoped<IValidator<Nudge>, NudgeValidator>();
        });

        var result = await Dispatcher(provider).SendAsync(new Nudge(0));

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task A_request_with_no_validator_passes_through()
    {
        var handler = new EchoHandler();
        await using var provider = Provider(services =>
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(handler));

        var result = await Dispatcher(provider).SendAsync(new Echo(string.Empty));

        Assert.Equal(string.Empty, result.Value);
        Assert.Single(handler.Calls);
    }

    [Fact]
    public async Task A_second_validator_can_be_the_one_that_objects()
    {
        var handler = new EchoHandler();
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(handler);
            services.AddScoped<IValidator<Echo>, EchoValidator>();
            services.AddScoped<IValidator<Echo>, LongEchoValidator>();
        });

        var result = await Dispatcher(provider).SendAsync(new Echo("hej"));

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task The_first_validator_that_objects_ends_it()
    {
        var second = new LongEchoValidator();
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(new EchoHandler());
            services.AddScoped<IValidator<Echo>, EchoValidator>();
            services.AddSingleton<IValidator<Echo>>(second);
        });

        await Dispatcher(provider).SendAsync(new Echo(string.Empty));

        Assert.Equal(0, second.Calls);
    }

    [Fact]
    public async Task The_cancellation_token_reaches_the_validator()
    {
        var validator = new TokenRecordingValidator();
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(new EchoHandler());
            services.AddSingleton<IValidator<Echo>>(validator);
        });

        using var cancellation = new CancellationTokenSource();

        await Dispatcher(provider).SendAsync(new Echo("hej"), cancellation.Token);

        Assert.Equal(cancellation.Token, validator.LastToken);
    }

    [Fact]
    public async Task Validation_runs_before_any_behaviour_registered_after_it()
    {
        var trace = new List<string>();
        await using var provider = Provider(services =>
        {
            services.AddSingleton<IRequestHandler<Echo, Result<string>>>(new EchoHandler());
            services.AddScoped<IValidator<Echo>, EchoValidator>();
            services.AddSingleton<IPipelineBehaviour<Echo, Result<string>>>(
                new TracingBehaviour("later", trace));
        });

        var result = await Dispatcher(provider).SendAsync(new Echo(string.Empty));

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(trace);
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
