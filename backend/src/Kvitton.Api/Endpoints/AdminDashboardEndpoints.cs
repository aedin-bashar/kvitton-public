using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Endpoints;

public sealed record AdminDashboardResponse(
    DateTimeOffset GeneratedAtUtc,
    DateTimeOffset StartedAtUtc,
    long UptimeSeconds,
    AdminDashboardUsersResponse Users,
    AdminDashboardReceiptsResponse Receipts,
    AdminDashboardQuotaResponse Quota,
    AdminDashboardProcessingResponse Processing,
    AdminDashboardDataQualityResponse DataQuality,
    IReadOnlyList<AdminDashboardWorkerResponse> Workers,
    IReadOnlyList<AdminDashboardDayResponse> DailyProcessing);

public sealed record AdminDashboardUsersResponse(
    int Total,
    int Verified,
    int Unverified,
    int LockedOut,
    int Admins);

public sealed record AdminDashboardReceiptsResponse(
    int Total,
    IReadOnlyList<AdminReceiptStatusTallyResponse> ByStatus);

public sealed record AdminReceiptStatusTallyResponse(string Status, int Count);

public sealed record AdminDashboardQuotaResponse(
    string PeriodKey,
    int LimitPages,
    int CompletedPages,
    int ReservedPages,
    int RemainingPages,
    bool ProviderReportedExhausted,
    int UsersWithUsage,
    int UsersAtCap);

public sealed record AdminDashboardProcessingResponse(
    int WindowDays,
    int Attempts,
    int Succeeded,
    int Failed,
    decimal? FailureRatePercent);

public sealed record AdminDashboardDataQualityResponse(
    int ConfirmedReceipts,
    int InconsistentTotals,
    int CorrectedReceipts);

public sealed record AdminDashboardWorkerResponse(
    string Name,
    DateTimeOffset? LastRunAtUtc,
    bool? LastRunSucceeded,
    long? SecondsSinceLastRun);

public sealed record AdminDashboardDayResponse(DateOnly Date, int Processed, int Failed);

public static class AdminDashboardEndpoints
{
    public static IEndpointRouteBuilder MapAdminDashboardEndpoint(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/dashboard", GetAsync).WithName("GetAdminDashboard");

        return admin;
    }

    internal static async Task<IResult> GetAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is null)
        {
            return Unidentified();
        }

        var result = await dispatcher
            .SendAsync(new GetAdminDashboard(), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(view => TypedResults.Ok(ToResponse(view)), Refuse);
    }

    private static AdminDashboardResponse ToResponse(AdminDashboardView view) => new(
        view.GeneratedAtUtc,
        view.StartedAtUtc,
        (long)Math.Max(0, view.Uptime.TotalSeconds),
        new AdminDashboardUsersResponse(
            view.Users.Total,
            view.Users.Verified,
            view.Users.Unverified,
            view.Users.LockedOut,
            view.Users.Admins),
        new AdminDashboardReceiptsResponse(
            view.Receipts.Total,
            [.. view.Receipts.ByStatus.Select(static tally =>
                new AdminReceiptStatusTallyResponse(tally.Status, tally.Count))]),
        new AdminDashboardQuotaResponse(
            view.Quota.PeriodKey,
            view.Quota.LimitPages,
            view.Quota.CompletedPages,
            view.Quota.ReservedPages,
            view.Quota.RemainingPages,
            view.Quota.ProviderReportedExhausted,
            view.Quota.UsersWithUsage,
            view.Quota.UsersAtCap),
        new AdminDashboardProcessingResponse(
            view.Processing.WindowDays,
            view.Processing.Attempts,
            view.Processing.Succeeded,
            view.Processing.Failed,
            view.Processing.FailureRatePercent),
        new AdminDashboardDataQualityResponse(
            view.DataQuality.ConfirmedReceipts,
            view.DataQuality.InconsistentTotals,
            view.DataQuality.CorrectedReceipts),
        [.. view.Workers.Select(static worker => new AdminDashboardWorkerResponse(
            worker.Name,
            worker.LastRunAtUtc,
            worker.LastRunSucceeded,
            worker.SecondsSinceLastRun))],
        [.. view.DailyProcessing.Select(static day =>
            new AdminDashboardDayResponse(day.Date, day.Processed, day.Failed))]);

    private static IResult Refuse(Error error) => TypedResults.Problem(
        title: "Dashboard could not be read",
        detail: "Kvitton could not answer that request.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
