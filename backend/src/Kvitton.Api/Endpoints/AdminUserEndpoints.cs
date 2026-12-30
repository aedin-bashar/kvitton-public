using System.Globalization;
using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Endpoints;

public sealed record AdminUserListResponse(
    IReadOnlyList<AdminUserSummaryResponse> Users,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record AdminUserSummaryResponse(
    Guid Id,
    string Email,
    bool EmailVerified,
    bool LockedOut,
    DateTimeOffset? LockoutEndsAtUtc,
    IReadOnlyList<string> Roles,
    DateTimeOffset? CreatedAtUtc,
    int PagesUsed,
    int EffectiveCap,
    int ReceiptCount);

public sealed record AdminUserDetailResponse(
    Guid Id,
    string Email,
    bool EmailVerified,
    bool LockedOut,
    DateTimeOffset? LockoutEndsAtUtc,
    int FailedAccessAttempts,
    IReadOnlyList<string> Roles,
    AdminUserProfileResponse? Profile,
    AdminUserQuotaResponse Quota,
    AdminUserReceiptsResponse Receipts);

public sealed record AdminUserProfileResponse(
    string DisplayName,
    string LanguageCode,
    string CurrencyCode,
    string? HomeCity,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record AdminUserQuotaResponse(
    string PeriodKey,
    int? CapOverride,
    int BonusPages,
    int PagesUsed,
    int PagesReserved,
    int EffectiveCap,
    int PagesRemaining);

public sealed record SetUserQuotaCapRequest(int? CapOverride);

public sealed record GrantUserBonusPagesRequest(int? Pages);

public sealed record SetUserRolesRequest(IReadOnlyList<string>? Roles);

public sealed record AdminUserReceiptsResponse(
    int Total,
    IReadOnlyList<AdminUserReceiptStatusTallyResponse> ByStatus);

public sealed record AdminUserReceiptStatusTallyResponse(string Status, int Count);

public static class AdminUserEndpoints
{
    public static IEndpointRouteBuilder MapAdminUserEndpoints(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/users", ListAsync).WithName("ListAdminUsers");
        admin.MapGet("/users/{id:guid}", GetAsync).WithName("GetAdminUser");
        admin.MapPut("/users/{id:guid}/quota-cap", SetQuotaCapAsync).WithName("SetUserQuotaCap");
        admin.MapPost("/users/{id:guid}/bonus-pages", GrantBonusPagesAsync).WithName("GrantUserBonusPages");

        admin.MapPost("/users/{id:guid}/lock", LockAsync).WithName("LockUser");
        admin.MapPost("/users/{id:guid}/unlock", UnlockAsync).WithName("UnlockUser");
        admin.MapPut("/users/{id:guid}/roles", SetRolesAsync).WithName("SetUserRoles");
        admin.MapDelete("/users/{id:guid}", DeleteAsync).WithName("DeleteUser");

        return admin;
    }

    internal static async Task<IResult> ListAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? search = null,
        string? verified = null,
        string? locked = null,
        string? role = null,
        string? sort = null,
        string? page = null,
        string? pageSize = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is null)
        {
            return Unidentified();
        }

        if (!TryParseBool(verified, out var wantedVerified) ||
            !TryParseBool(locked, out var wantedLocked) ||
            !TryParseRole(role, out var wantedRole) ||
            !TryParseSort(sort, out var wantedSort) ||
            !TryParseCount(page, 1, out var wantedPage) ||
            !TryParseCount(pageSize, ListAdminUsers.DefaultPageSize, out var wantedPageSize))
        {
            return MalformedQuery();
        }

        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var result = await dispatcher.SendAsync(
            new ListAdminUsers(
                term,
                wantedVerified,
                wantedLocked,
                wantedRole,
                wantedSort,
                wantedPage,
                wantedPageSize),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            listed => TypedResults.Ok(new AdminUserListResponse(
                [.. listed.Rows.Select(static row => new AdminUserSummaryResponse(
                    row.UserId,
                    row.Email,
                    row.EmailVerified,
                    row.LockedOut,
                    row.LockoutEndsAtUtc,
                    row.Roles,
                    row.CreatedAtUtc,
                    row.PagesUsed,
                    row.EffectiveCap,
                    row.ReceiptCount))],
                wantedPage,
                wantedPageSize,
                listed.TotalCount)),
            Refuse);
    }

    internal static async Task<IResult> GetAsync(
        Guid id,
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

        if (id == Guid.Empty)
        {
            return NotFoundUser();
        }

        var result = await dispatcher
            .SendAsync(new GetAdminUser(id), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(user => TypedResults.Ok(ToResponse(user)), Refuse);
    }

    internal static async Task<IResult> SetQuotaCapAsync(
        Guid id,
        SetUserQuotaCapRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(httpContext);

        if (currentUser.UserId is not { } adminId || currentUser.Email is not { } adminEmail)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundUser();
        }

        var result = await dispatcher.SendAsync(
            new SetUserQuotaCap(adminId, adminEmail, DescribeCaller(httpContext), id, request?.CapOverride),
            cancellationToken).ConfigureAwait(false);

        return result.Match(quota => TypedResults.Ok(ToQuotaResponse(quota)), Refuse);
    }

    internal static async Task<IResult> GrantBonusPagesAsync(
        Guid id,
        GrantUserBonusPagesRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(httpContext);

        if (currentUser.UserId is not { } adminId || currentUser.Email is not { } adminEmail)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundUser();
        }

        var result = await dispatcher.SendAsync(
            new GrantUserBonusPages(adminId, adminEmail, DescribeCaller(httpContext), id, request?.Pages ?? 0),
            cancellationToken).ConfigureAwait(false);

        return result.Match(quota => TypedResults.Ok(ToQuotaResponse(quota)), Refuse);
    }

    internal static Task<IResult> LockAsync(
        Guid id,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        HttpContext httpContext,
        CancellationToken cancellationToken) =>
        MutateAsync(
            id,
            dispatcher,
            currentUser,
            httpContext,
            static (admin, email, ip, target) => new LockUser(admin, email, ip, target),
            cancellationToken);

    internal static Task<IResult> UnlockAsync(
        Guid id,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        HttpContext httpContext,
        CancellationToken cancellationToken) =>
        MutateAsync(
            id,
            dispatcher,
            currentUser,
            httpContext,
            static (admin, email, ip, target) => new UnlockUser(admin, email, ip, target),
            cancellationToken);

    internal static async Task<IResult> SetRolesAsync(
        Guid id,
        SetUserRolesRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(httpContext);

        if (currentUser.UserId is not { } adminId || currentUser.Email is not { } adminEmail)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundUser();
        }

        if (request?.Roles is not { } requested || !TryNormaliseRoles(requested, out var roles))
        {
            return MalformedRoles();
        }

        var result = await dispatcher.SendAsync(
            new SetUserRoles(adminId, adminEmail, DescribeCaller(httpContext), id, roles),
            cancellationToken).ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    internal static Task<IResult> DeleteAsync(
        Guid id,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        HttpContext httpContext,
        CancellationToken cancellationToken) =>
        MutateAsync(
            id,
            dispatcher,
            currentUser,
            httpContext,
            static (admin, email, ip, target) => new DeleteUser(admin, email, ip, target),
            cancellationToken);

    private static async Task<IResult> MutateAsync(
        Guid id,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        HttpContext httpContext,
        Func<Guid, string, string?, Guid, IRequest<Result>> toCommand,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(httpContext);

        if (currentUser.UserId is not { } adminId || currentUser.Email is not { } adminEmail)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundUser();
        }

        var result = await dispatcher.SendAsync(
            toCommand(adminId, adminEmail, DescribeCaller(httpContext), id),
            cancellationToken).ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    private static bool TryNormaliseRoles(
        IReadOnlyList<string> input,
        out IReadOnlyList<string> normalised)
    {
        var result = new List<string>(input.Count);

        foreach (var value in input)
        {
            if (!TryParseRole(value, out var role) || role is null)
            {
                normalised = [];

                return false;
            }

            result.Add(role);
        }

        normalised = result;

        return true;
    }

    private static string DescribeCaller(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static AdminUserQuotaResponse ToQuotaResponse(AdminUserQuota quota) => new(
        quota.PeriodKey,
        quota.CapOverride,
        quota.BonusPages,
        quota.PagesUsed,
        quota.PagesReserved,
        quota.EffectiveCap,
        quota.PagesRemaining);

    private static AdminUserDetailResponse ToResponse(AdminUserDetail user) => new(
        user.UserId,
        user.Email,
        user.EmailVerified,
        user.LockedOut,
        user.LockoutEndsAtUtc,
        user.FailedAccessAttempts,
        user.Roles,
        user.Profile is { } profile
            ? new AdminUserProfileResponse(
                profile.DisplayName,
                profile.LanguageCode,
                profile.CurrencyCode,
                profile.HomeCity,
                profile.CreatedAtUtc,
                profile.UpdatedAtUtc)
            : null,
        new AdminUserQuotaResponse(
            user.Quota.PeriodKey,
            user.Quota.CapOverride,
            user.Quota.BonusPages,
            user.Quota.PagesUsed,
            user.Quota.PagesReserved,
            user.Quota.EffectiveCap,
            user.Quota.PagesRemaining),
        BuildReceipts(user.ReceiptsByStatus, user.ReceiptTotal));

    private static AdminUserReceiptsResponse BuildReceipts(
        IReadOnlyList<AdminUserReceiptStatusCount> counts,
        int total)
    {
        var byStatus = counts.ToDictionary(row => row.Status, row => row.Count);

        var tallies = Enum.GetValues<ReceiptStatus>()
            .Select(status => new AdminUserReceiptStatusTallyResponse(
                CamelCase(status.ToString()),
                byStatus.GetValueOrDefault(status)))
            .ToArray();

        return new AdminUserReceiptsResponse(total, tallies);
    }

    private static bool TryParseBool(string? value, out bool? parsed)
    {
        parsed = null;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (bool.TryParse(value, out var result))
        {
            parsed = result;

            return true;
        }

        return false;
    }

    private static bool TryParseRole(string? value, out string? role)
    {
        role = null;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (string.Equals(value, KvittonRoles.User, StringComparison.OrdinalIgnoreCase))
        {
            role = KvittonRoles.User;

            return true;
        }

        if (string.Equals(value, KvittonRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            role = KvittonRoles.Admin;

            return true;
        }

        return false;
    }

    private static bool TryParseSort(string? value, out AdminUserSort sort)
    {
        sort = AdminUserSort.EmailAscending;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (string.Equals(value, "email", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(value, "newest", StringComparison.OrdinalIgnoreCase))
        {
            sort = AdminUserSort.NewestFirst;

            return true;
        }

        if (string.Equals(value, "pagesUsed", StringComparison.OrdinalIgnoreCase))
        {
            sort = AdminUserSort.PagesUsedDescending;

            return true;
        }

        return false;
    }

    private static bool TryParseCount(string? value, int fallback, out int count)
    {
        count = fallback;

        return string.IsNullOrEmpty(value)
            || int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out count);
    }

    private static string CamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];

    private static IResult Refuse(Error error)
    {
        if (error == AdminErrors.UserNotFound)
        {
            return NotFoundUser();
        }

        if (error == AdminErrors.CannotTargetSelf)
        {
            return TypedResults.Problem(
                title: "Not a change you can make to your own account",
                detail: "Locking or deleting your own account, or changing your own roles, has to be "
                    + "done by another administrator.",
                statusCode: StatusCodes.Status400BadRequest,
                extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });
        }

        return TypedResults.Problem(
            title: "Request could not be answered",
            detail: "Kvitton could not answer that request.",
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });
    }

    private static IResult NotFoundUser() => TypedResults.Problem(
        title: "No such account",
        detail: "Kvitton has no account with that id.",
        statusCode: StatusCodes.Status404NotFound,
        extensions: new Dictionary<string, object?> { ["errorCode"] = AdminErrors.UserNotFound.Code });

    private static IResult MalformedRoles() => TypedResults.Problem(
        title: "Not a role set",
        detail: "roles must be present and every entry must be user or admin, with no duplicates.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "validation.failed" });

    private static IResult MalformedQuery() => TypedResults.Problem(
        title: "Not an account query",
        detail: "verified and locked must be true or false, role must be user or admin, sort must "
            + "be email, newest or pagesUsed, and page and pageSize must be whole numbers.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "validation.failed" });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
