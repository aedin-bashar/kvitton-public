using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kvitton.Infrastructure.Persistence;

public static class DatabaseSchemaGuard
{
    private const string LoggerCategory = "Kvitton.Infrastructure.Persistence.DatabaseSchemaGuard";

    public static async Task VerifyAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        using var scope = services.CreateScope();

        var logger = scope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(LoggerCategory);

        var context = scope.ServiceProvider.GetRequiredService<KvittonDbContext>();

        IReadOnlyCollection<string> pendingMigrations;

        try
        {
            pendingMigrations = (await context.Database
                .GetPendingMigrationsAsync(cancellationToken)
                .ConfigureAwait(false)).ToList();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            const string message =
                "The database schema could not be verified, so the API will not start. The " +
                "database was unreachable, or the connection string in " +
                "'ConnectionStrings:Kvitton' points somewhere the application cannot open.";

            logger.LogCritical(exception, "{Message}", message);

            throw new InvalidOperationException(message, exception);
        }

        var drift = DescribeSchemaDrift(pendingMigrations);

        if (drift is not null)
        {
            logger.LogCritical("{Message}", drift);

            throw new InvalidOperationException(drift);
        }

        logger.LogInformation(
            "Database schema verified: no pending migrations. The API applies none — the " +
            "deployment pipeline does.");
    }

    internal static string? DescribeSchemaDrift(IReadOnlyCollection<string> pendingMigrations)
    {
        ArgumentNullException.ThrowIfNull(pendingMigrations);

        if (pendingMigrations.Count == 0)
        {
            return null;
        }

        var count = pendingMigrations.Count == 1
            ? "1 migration has"
            : $"{pendingMigrations.Count} migrations have";

        return
            $"The database schema is behind the application: {count} not been applied " +
            $"({string.Join(", ", pendingMigrations)}). The database may also be empty or not " +
            "exist yet. The API never applies migrations (decision 7) — the deployment pipeline " +
            "does, with `dotnet ef database update`. Locally: dotnet ef database update " +
            "--project backend/src/Kvitton.Infrastructure --startup-project backend/src/Kvitton.Api";
    }
}
