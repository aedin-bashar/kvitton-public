using System.Globalization;
using System.Text;
using Kvitton.Api.RateLimiting;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Export;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Endpoints;

public sealed record ExportCsvRequest(string? Status, string? Category);

public sealed record ExportXlsxRequest(string? Status, string? Category);

public sealed record ExportPdfRequest(string? From, string? To);

public sealed record ExportArchiveRequest(string? Status, string? Category);

public static class ExportEndpoints
{
    private const string XlsxContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private const string PdfContentType = "application/pdf";

    private const string ZipContentType = "application/zip";

    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapPost("/api/export/csv", ExportCsvAsync)
            .WithName("ExportReceiptsCsv")
            .RequireAuthorization()
            .RequireRateLimiting(KvittonRateLimitPolicies.Export);

        endpoints
            .MapPost("/api/export/xlsx", ExportXlsxAsync)
            .WithName("ExportReceiptsXlsx")
            .RequireAuthorization()
            .RequireRateLimiting(KvittonRateLimitPolicies.Export);

        endpoints
            .MapPost("/api/export/pdf", ExportPdfAsync)
            .WithName("ExportReceiptsPdf")
            .RequireAuthorization()
            .RequireRateLimiting(KvittonRateLimitPolicies.Export);

        endpoints
            .MapPost("/api/export/archive", ExportArchiveAsync)
            .WithName("ExportReceiptsArchive")
            .RequireAuthorization()
            .RequireRateLimiting(KvittonRateLimitPolicies.Export);

        return endpoints;
    }

    internal static async Task<IResult> ExportCsvAsync(
        ExportCsvRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!ReceiptEndpoints.TryParseStatus(request?.Status, out var status) ||
            !ReceiptEndpoints.TryParseCategory(request?.Category, out var category))
        {
            return MalformedFilter();
        }

        var result = await dispatcher
            .SendAsync(new ExportReceiptsCsv(userId, status, category), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(Download, Refuse);
    }

    internal static async Task<IResult> ExportXlsxAsync(
        ExportXlsxRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!ReceiptEndpoints.TryParseStatus(request?.Status, out var status) ||
            !ReceiptEndpoints.TryParseCategory(request?.Category, out var category))
        {
            return MalformedFilter();
        }

        var result = await dispatcher
            .SendAsync(new ExportReceiptsXlsx(userId, status, category), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(DownloadXlsx, Refuse);
    }

    internal static async Task<IResult> ExportPdfAsync(
        ExportPdfRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseDate(request?.From, out var from) || !TryParseDate(request?.To, out var to))
        {
            return MalformedPeriod();
        }

        var result = await dispatcher
            .SendAsync(new ExportReceiptsPdf(userId, from, to), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(DownloadPdf, Refuse);
    }

    internal static async Task<IResult> ExportArchiveAsync(
        ExportArchiveRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!ReceiptEndpoints.TryParseStatus(request?.Status, out var status) ||
            !ReceiptEndpoints.TryParseCategory(request?.Category, out var category))
        {
            return MalformedFilter();
        }

        var result = await dispatcher
            .SendAsync(new ExportReceiptsArchive(userId, status, category), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(DownloadArchive, Refuse);
    }

    private static IResult Download(ReceiptCsvExport export)
    {
        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(export.Csv);

        var bytes = new byte[preamble.Length + body.Length];
        preamble.CopyTo(bytes, 0);
        body.CopyTo(bytes, preamble.Length);

        return TypedResults.File(bytes, "text/csv; charset=utf-8", export.FileName);
    }

    private static IResult DownloadXlsx(ReceiptXlsxExport export) =>
        TypedResults.File(export.Bytes, XlsxContentType, export.FileName);

    private static IResult DownloadPdf(ReceiptPdfExport export) =>
        TypedResults.File(export.Bytes, PdfContentType, export.FileName);

    private static IResult DownloadArchive(ReceiptArchiveExport export) =>
        TypedResults.File(export.Bytes, ZipContentType, export.FileName);

    private static bool TryParseDate(string? value, out DateOnly? date)
    {
        date = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!DateOnly.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed))
        {
            return false;
        }

        date = parsed;

        return true;
    }

    private static IResult MalformedFilter() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a receipt filter",
        "status must be a receipt status name, and category must be a category id or the word none.",
        "validation.failed");

    private static IResult MalformedPeriod() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a period",
        "from and to must be dates written as yyyy-MM-dd, both given or neither.",
        "validation.failed");

    private static IResult Refuse(Error error) => Problem(
        StatusCodes.Status400BadRequest,
        "Export could not be produced",
        "That request could not be understood.",
        error.Code);

    private static IResult Unidentified() => Problem(
        StatusCodes.Status401Unauthorized,
        "Invalid credentials",
        "That token does not identify an account.",
        "auth.invalid_credentials");

    private static IResult Problem(int statusCode, string title, string detail, string errorCode) =>
        TypedResults.Problem(
            title: title,
            detail: detail,
            statusCode: statusCode,
            extensions: new Dictionary<string, object?>
            {
                ["errorCode"] = errorCode,
            });
}
