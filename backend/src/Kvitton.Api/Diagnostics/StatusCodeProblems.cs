using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Kvitton.Api.Diagnostics;

public static class StatusCodeProblems
{
    public const string ApiPrefix = "/api";

    public static IApplicationBuilder UseKvittonApiStatusCodeProblems(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return app.UseWhen(
            static context => context.Request.Path.StartsWithSegments(ApiPrefix),
            static branch => branch.UseStatusCodePages(WriteProblemAsync));
    }

    public static string CodeFor(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "request.malformed",
        StatusCodes.Status404NotFound => "request.not_found",
        StatusCodes.Status405MethodNotAllowed => "request.method_not_allowed",
        StatusCodes.Status415UnsupportedMediaType => "request.unsupported_media_type",
        _ => "request.rejected",
    };

    private static bool IsAnsweredElsewhere(int statusCode) =>
        statusCode is StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden;

    private static async Task WriteProblemAsync(StatusCodeContext context)
    {
        var httpContext = context.HttpContext;
        var statusCode = httpContext.Response.StatusCode;

        if (IsAnsweredElsewhere(statusCode))
        {
            return;
        }

        var problems = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();

        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = statusCode,
                Title = TitleFor(statusCode),
                Detail = DetailFor(statusCode),
                Extensions = { ["errorCode"] = CodeFor(statusCode) },
            },
        });
    }

    private static string TitleFor(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "Malformed request",
        StatusCodes.Status404NotFound => "No such endpoint",
        StatusCodes.Status405MethodNotAllowed => "Method not allowed",
        StatusCodes.Status415UnsupportedMediaType => "Unsupported media type",
        _ => "Request rejected",
    };

    private static string DetailFor(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "The request could not be read.",
        StatusCodes.Status404NotFound => "This API endpoint does not exist.",
        StatusCodes.Status405MethodNotAllowed => "This endpoint does not accept that method.",
        StatusCodes.Status415UnsupportedMediaType => "The request's content type is not supported here.",
        _ => "The request was refused.",
    };
}
