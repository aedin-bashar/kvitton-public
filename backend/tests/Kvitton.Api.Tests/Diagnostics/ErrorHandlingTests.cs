using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kvitton.Api.Diagnostics;
using Kvitton.Api.Endpoints;
using Kvitton.Api.RateLimiting;
using Kvitton.Api.Tests.Endpoints;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kvitton.Api.Tests.Diagnostics;

public class ErrorHandlingTests
{
    [Fact]
    public async Task An_unhandled_exception_becomes_a_problem_document()
    {
        await using var harness = await Harness.StartAsync();

        using var response = await harness.GetAsync("/probe/throw");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = await harness.ReadJsonAsync(response);

        Assert.Equal("internal.error", document.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(500, document.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task An_unhandled_exception_tells_the_client_nothing_about_the_cause()
    {
        await using var harness = await Harness.StartAsync();

        using var response = await harness.GetAsync("/probe/throw");

        var body = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain(Harness.SecretInExceptionMessage, body, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(InvalidOperationException), body, StringComparison.Ordinal);
        Assert.DoesNotContain("Kvitton.Api.Tests", body, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_development_environment_answers_exactly_the_same_way()
    {
        await using var harness = await Harness.StartAsync(environment: Environments.Development);

        using var response = await harness.GetAsync("/probe/throw");

        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(Harness.SecretInExceptionMessage, body, StringComparison.Ordinal);

        using var document = JsonDocument.Parse(body);

        Assert.Equal("internal.error", document.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Every_response_carries_a_correlation_id_header()
    {
        await using var harness = await Harness.StartAsync();

        using var succeeded = await harness.GetAsync("/probe/ok");
        using var failed = await harness.GetAsync("/probe/throw");

        Assert.NotNull(Harness.CorrelationIdOf(succeeded));
        Assert.NotNull(Harness.CorrelationIdOf(failed));
    }

    [Fact]
    public async Task Each_request_gets_its_own_correlation_id()
    {
        await using var harness = await Harness.StartAsync();

        using var first = await harness.GetAsync("/probe/ok");
        using var second = await harness.GetAsync("/probe/ok");

        Assert.NotEqual(Harness.CorrelationIdOf(first), Harness.CorrelationIdOf(second));
    }

    [Fact]
    public async Task A_correlation_id_supplied_by_the_caller_is_ignored()
    {
        await using var harness = await Harness.StartAsync();

        using var response = await harness.GetAsync(
            "/probe/ok",
            (CorrelationIdMiddleware.HeaderName, "chosen-by-the-caller"));

        Assert.NotEqual("chosen-by-the-caller", Harness.CorrelationIdOf(response));
    }

    [Fact]
    public async Task The_error_body_quotes_the_same_id_as_the_header()
    {
        await using var harness = await Harness.StartAsync();

        using var response = await harness.GetAsync("/probe/throw");

        using var document = await harness.ReadJsonAsync(response);

        Assert.Equal(
            Harness.CorrelationIdOf(response),
            document.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task The_correlation_id_reaches_the_log_scope()
    {
        await using var harness = await Harness.StartAsync();

        using var response = await harness.GetAsync("/probe/throw");

        var correlationId = Harness.CorrelationIdOf(response);

        Assert.Contains(
            harness.LoggedScopes,
            scope => scope.TryGetValue("CorrelationId", out var value)
                && Equals(value?.ToString(), correlationId));
    }

    [Fact]
    public async Task An_exception_is_logged_whole_even_though_the_response_says_nothing()
    {
        await using var harness = await Harness.StartAsync();

        (await harness.GetAsync("/probe/throw")).Dispose();

        var logged = Assert.Single(harness.LoggedErrors);

        Assert.IsType<InvalidOperationException>(logged);
        Assert.Contains(Harness.SecretInExceptionMessage, logged.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_problem_from_an_endpoint_keeps_its_code_and_gains_a_trace_id()
    {
        await using var harness = await Harness.StartAsync();

        using var response = await harness.PostAsync("/api/auth/login", new { email = "", password = "" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        using var document = await harness.ReadJsonAsync(response);

        Assert.Equal("auth.invalid_credentials", document.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(
            Harness.CorrelationIdOf(response),
            document.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task A_validation_problem_keeps_its_errors_and_gains_a_trace_id()
    {
        await using var harness = await Harness.StartAsync();

        using var response = await harness.PostAsync(
            "/api/auth/register",
            new { email = "someone@example.com", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await harness.ReadJsonAsync(response);

        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
        Assert.True(document.RootElement.TryGetProperty("errors", out _));
        Assert.Equal(
            Harness.CorrelationIdOf(response),
            document.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task The_rate_limiters_rejection_gains_a_trace_id_too()
    {
        await using var harness = await Harness.StartAsync(("RateLimiting:AuthPermitPerMinute", "1"));

        (await harness.PostAsync("/api/auth/login", new { email = "a@b.c", password = "x" })).Dispose();

        using var refused = await harness.PostAsync("/api/auth/login", new { email = "a@b.c", password = "x" });

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);

        using var document = await harness.ReadJsonAsync(refused);

        Assert.Equal("rate_limit.exceeded", document.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(
            Harness.CorrelationIdOf(refused),
            document.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task A_bad_request_exception_keeps_its_own_status_instead_of_becoming_a_500()
    {
        await using var harness = await Harness.StartAsync();

        using var response = await harness.GetAsync("/probe/bad-request");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = await harness.ReadJsonAsync(response);

        Assert.Equal("validation.failed", document.RootElement.GetProperty("errorCode").GetString());
        Assert.Empty(harness.LoggedErrors);
    }

    [Fact]
    public async Task A_caller_who_hung_up_is_not_logged_as_a_fault()
    {
        var recorder = new RecordingLoggerProvider();

        var handler = new KvittonExceptionHandler(
            new StubProblemDetailsService(),
            new LoggerFactory([recorder]).CreateLogger<KvittonExceptionHandler>());

        using var aborted = new CancellationTokenSource();

        await aborted.CancelAsync();

        var context = new DefaultHttpContext { RequestAborted = aborted.Token };

        var handled = await handler.TryHandleAsync(context, new OperationCanceledException(), CancellationToken.None);

        Assert.True(handled);
        Assert.Empty(recorder.Errors);
    }

    private sealed class Harness : IAsyncDisposable
    {
        public const string SecretInExceptionMessage = "connection string to the production database";

        private readonly WebApplication _app;
        private readonly HttpClient _client;
        private readonly RecordingLoggerProvider _recorder;

        private Harness(WebApplication app, HttpClient client, RecordingLoggerProvider recorder)
        {
            _app = app;
            _client = client;
            _recorder = recorder;
        }

        public IReadOnlyList<Exception> LoggedErrors => _recorder.Errors;

        public IReadOnlyList<IReadOnlyDictionary<string, object?>> LoggedScopes => _recorder.Scopes;

        public static async Task<Harness> StartAsync(params (string Key, string Value)[] settings) =>
            await StartAsync(Environments.Production, settings);

        public static async Task<Harness> StartAsync(
            string environment,
            params (string Key, string Value)[] settings)
        {
            var recorder = new RecordingLoggerProvider();

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = environment,
            });

            builder.WebHost.UseTestServer();

            builder.Configuration.AddInMemoryCollection(
                settings.ToDictionary(setting => setting.Key, setting => (string?)setting.Value));

            builder.Logging.ClearProviders();
            builder.Logging.AddProvider(recorder);
            builder.Logging.SetMinimumLevel(LogLevel.Debug);

            builder.Services.AddKvittonProblemDetails();
            builder.Services.AddKvittonRateLimiting(builder.Configuration);
            builder.Services.AddRouting();
            builder.Services.AddAuthorization();

            builder.Services.AddScoped<IIdentityService, StubIdentityService>();
            builder.Services.AddScoped<IAdminSettingsStore, StubAdminSettingsStore>();
            builder.Services.AddScoped<IEmailVerificationSender, StubEmailVerificationSender>();
            builder.Services.AddScoped<IPasswordResetSender, StubPasswordResetSender>();
            builder.Services.AddScoped<IAccessTokenIssuer, StubAccessTokenIssuer>();
            builder.Services.AddScoped<IRefreshTokenService, StubRefreshTokenService>();
            builder.Services.AddScoped<ICurrentUser, StubCurrentUser>();

            var app = builder.Build();

            app.UseKvittonCorrelationId();
            app.UseExceptionHandler();
            app.UseRateLimiter();
            app.UseAuthorization();

            app.MapGet("/probe/ok", () => TypedResults.Ok(new { ok = true }));

            app.MapGet("/probe/throw", void () =>
                throw new InvalidOperationException(
                    $"Something failed while reading the {SecretInExceptionMessage}."));

            app.MapGet("/probe/bad-request", void () =>
                throw new BadHttpRequestException("Malformed.", StatusCodes.Status400BadRequest));

            app.MapAuthEndpoints();

            await app.StartAsync();

            return new Harness(app, app.GetTestClient(), recorder);
        }

        public static string? CorrelationIdOf(HttpResponseMessage response) =>
            response.Headers.TryGetValues(CorrelationIdMiddleware.HeaderName, out var values)
                ? values.Single()
                : null;

        public async Task<HttpResponseMessage> GetAsync(string path, params (string Name, string Value)[] headers)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);

            foreach (var (name, value) in headers)
            {
                request.Headers.Add(name, value);
            }

            return await _client.SendAsync(request);
        }

        public async Task<HttpResponseMessage> PostAsync(string path, object body) =>
            await _client.PostAsync(path, JsonContent.Create(body));

        public async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
            JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        public async ValueTask DisposeAsync()
        {
            _client.Dispose();

            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider, ISupportExternalScope
    {
        private readonly List<Exception> _errors = [];
        private readonly List<IReadOnlyDictionary<string, object?>> _scopes = [];

        private IExternalScopeProvider? _scopeProvider;

        public IReadOnlyList<Exception> Errors
        {
            get
            {
                lock (_errors)
                {
                    return [.. _errors];
                }
            }
        }

        public IReadOnlyList<IReadOnlyDictionary<string, object?>> Scopes
        {
            get
            {
                lock (_scopes)
                {
                    return [.. _scopes];
                }
            }
        }

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopeProvider = scopeProvider;

        public ILogger CreateLogger(string categoryName) => new Recorder(this);

        public void Dispose()
        {
        }

        private void Record(LogLevel level, Exception? exception)
        {
            if (level >= LogLevel.Error && exception is not null)
            {
                lock (_errors)
                {
                    _errors.Add(exception);
                }
            }

            _scopeProvider?.ForEachScope(
                (scope, _) =>
                {
                    if (scope is not IEnumerable<KeyValuePair<string, object>> pairs)
                    {
                        return;
                    }

                    lock (_scopes)
                    {
                        _scopes.Add(pairs.ToDictionary(
                            pair => pair.Key,
                            pair => (object?)pair.Value,
                            StringComparer.Ordinal));
                    }
                },
                state: 0);
        }

        private sealed class Recorder(RecordingLoggerProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => owner._scopeProvider?.Push(state);

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) => owner.Record(logLevel, exception);
        }
    }

    private sealed class StubProblemDetailsService : IProblemDetailsService
    {
        public ValueTask WriteAsync(ProblemDetailsContext context) => ValueTask.CompletedTask;

        public ValueTask<bool> TryWriteAsync(ProblemDetailsContext context) => ValueTask.FromResult(true);
    }
}
