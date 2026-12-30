using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Endpoints;

public sealed record AdminQuotaResponse(
    AdminQuotaGlobalResponse Global,
    IReadOnlyList<AdminQuotaUserResponse> Users,
    IReadOnlyList<AdminQuotaWaitingResponse> WaitingQueue);

public sealed record AdminQuotaGlobalResponse(
    string PeriodKey,
    int LimitPages,
    int CompletedPages,
    int ReservedPages,
    int RemainingPages,
    bool ProviderReportedExhausted,
    int UsersWithUsage,
    int UsersAtCap);

public sealed record AdminQuotaUserResponse(
    Guid UserId,
    string Email,
    IReadOnlyList<string> Roles,
    int PagesUsed,
    int PagesReserved,
    int? CapOverride,
    int BonusPages,
    int EffectiveCap,
    int WaitingCount);

public sealed record AdminQuotaWaitingResponse(
    Guid ReceiptId,
    Guid UserId,
    string Email,
    DateTimeOffset WaitingSinceUtc,
    string WaitingReason,
    DateTimeOffset? NextAutomaticRetryAtUtc);

public static class AdminQuotaEndpoints
{
    public static IEndpointRouteBuilder MapAdminQuotaEndpoint(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/quota", GetAsync).WithName("GetAdminQuota");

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
            .SendAsync(new GetAdminQuota(), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(view => TypedResults.Ok(ToResponse(view)), Refuse);
    }

    private static AdminQuotaResponse ToResponse(AdminQuotaView view) => new(
        new AdminQuotaGlobalResponse(
            view.Global.PeriodKey,
            view.Global.LimitPages,
            view.Global.CompletedPages,
            view.Global.ReservedPages,
            view.Global.RemainingPages,
            view.Global.ProviderReportedExhausted,
            view.Global.UsersWithUsage,
            view.Global.UsersAtCap),
        [.. view.Users.Select(static row => new AdminQuotaUserResponse(
            row.UserId,
            row.Email,
            row.Roles,
            row.PagesUsed,
            row.PagesReserved,
            row.CapOverride,
            row.BonusPages,
            row.EffectiveCap,
            row.WaitingCount))],
        [.. view.WaitingQueue.Select(static row => new AdminQuotaWaitingResponse(
            row.ReceiptId.Value,
            row.UserId,
            row.Email,
            row.WaitingSinceUtc,
            row.WaitingReason.ToString(),
            row.NextAutomaticRetryAtUtc))]);

    private static IResult Refuse(Error error) => TypedResults.Problem(
        title: "Quota screen could not be read",
        detail: "Kvitton could not answer that request.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
