using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Kvitton.Api.Diagnostics;

internal sealed class KvittonExceptionHandler : IExceptionHandler
{
    private const string InternalErrorCode = "internal.error";

    private const string ValidationFailedCode = "validation.failed";

    private readonly IProblemDetailsService _problemDetailsService;
    private readonly ILogger<KvittonExceptionHandler> _logger;

    public KvittonExceptionHandler(
        IProblemDetailsService problemDetailsService,
        ILogger<KvittonExceptionHandler> logger)
    {
        _problemDetailsService = problemDetailsService;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation(
                "The caller disconnected before {Method} {Path} finished. Nothing was sent.",
                httpContext.Request.Method,
                httpContext.Request.Path);

            return true;
        }

        httpContext.Response.Headers[CorrelationIdMiddleware.HeaderName] = httpContext.TraceIdentifier;

        var problem = Describe(exception);

        if (problem.Status >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(
                exception,
                "Unhandled {ExceptionType} while serving {Method} {Path}. Answered {StatusCode} " +
                "with '{ErrorCode}'; the client was told nothing about the cause, so this line is " +
                "the only record of it. Match it to a user's report by the correlation id.",
                exception.GetType().FullName,
                httpContext.Request.Method,
                httpContext.Request.Path,
                problem.Status,
                problem.ErrorCode);
        }
        else
        {
            _logger.LogInformation(
                exception,
                "Rejected {Method} {Path} with {StatusCode} '{ErrorCode}': the request could not be read.",
                httpContext.Request.Method,
                httpContext.Request.Path,
                problem.Status,
                problem.ErrorCode);
        }

        httpContext.Response.StatusCode = problem.Status;

        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = problem.Status,
                Title = problem.Title,
                Detail = problem.Detail,
                Extensions = { ["errorCode"] = problem.ErrorCode },
            },
        }).ConfigureAwait(false);
    }

    private static (int Status, string Title, string Detail, string ErrorCode) Describe(Exception exception) =>
        exception switch
        {
            BadHttpRequestException badRequest => (
                badRequest.StatusCode,
                "Bad request",
                "The request could not be read.",
                ValidationFailedCode),

            _ => (
                StatusCodes.Status500InternalServerError,
                "Something went wrong",
                "Kvitton could not complete that request. Quote the traceId if you report it.",
                InternalErrorCode),
        };
}
