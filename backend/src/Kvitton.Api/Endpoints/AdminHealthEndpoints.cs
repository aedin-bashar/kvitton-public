using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;

namespace Kvitton.Api.Endpoints;

public sealed record AdminHealthResponse(
    DateTimeOffset GeneratedAtUtc,
    DateTimeOffset StartedAtUtc,
    long UptimeSeconds,
    AdminHealthDatabaseResponse Database,
    IReadOnlyList<AdminDashboardWorkerResponse> Workers,
    AdminHealthMigrationsResponse Migrations,
    AdminHealthAnalysisProviderResponse AnalysisProvider);

public sealed record AdminHealthDatabaseResponse(
    long TotalBytes,
    long ImageStorageBytes,
    IReadOnlyList<AdminHealthTableSizeResponse> LargestTables);

public sealed record AdminHealthTableSizeResponse(string TableName, long Bytes);

public sealed record AdminHealthMigrationsResponse(
    bool IsCurrent,
    string? LatestAppliedMigration,
    IReadOnlyList<string> PendingMigrations);

public sealed record AdminHealthAnalysisProviderResponse(
    string Provider,
    bool AzureEndpointConfigured,
    bool AzureApiKeyConfigured);

public static class AdminHealthEndpoints
{
    public static IEndpointRouteBuilder MapAdminHealthEndpoint(this IEndpointRouteBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);

        admin.MapGet("/health", GetAsync).WithName("GetAdminHealth");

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
            .SendAsync(new GetAdminHealth(), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(view => TypedResults.Ok(ToResponse(view)), Refuse);
    }

    private static AdminHealthResponse ToResponse(AdminHealthView view) => new(
        view.GeneratedAtUtc,
        view.StartedAtUtc,
        (long)Math.Max(0, view.Uptime.TotalSeconds),
        new AdminHealthDatabaseResponse(
            view.Database.TotalBytes,
            view.Database.ImageStorageBytes,
            [.. view.Database.LargestTables.Select(static table =>
                new AdminHealthTableSizeResponse(table.TableName, table.Bytes))]),
        [.. view.Workers.Select(static worker => new AdminDashboardWorkerResponse(
            worker.Name,
            worker.LastRunAtUtc,
            worker.LastRunSucceeded,
            worker.SecondsSinceLastRun))],
        new AdminHealthMigrationsResponse(
            view.Migrations.IsCurrent,
            view.Migrations.LatestAppliedMigration,
            view.Migrations.PendingMigrations),
        new AdminHealthAnalysisProviderResponse(
            view.AnalysisProvider.Provider,
            view.AnalysisProvider.AzureEndpointConfigured,
            view.AnalysisProvider.AzureApiKeyConfigured));

    private static IResult Refuse(Error error) => TypedResults.Problem(
        title: "Health could not be read",
        detail: "Kvitton could not answer that request.",
        statusCode: StatusCodes.Status400BadRequest,
        extensions: new Dictionary<string, object?> { ["errorCode"] = error.Code });

    private static IResult Unidentified() => TypedResults.Problem(
        title: "Invalid credentials",
        detail: "That token does not identify an account.",
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.invalid_credentials" });
}
