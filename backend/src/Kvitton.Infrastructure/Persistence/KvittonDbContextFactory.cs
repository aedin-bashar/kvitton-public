using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Kvitton.Infrastructure.Persistence;

public class KvittonDbContextFactory : IDesignTimeDbContextFactory<KvittonDbContext>
{
    private const string ConnectionStringName = KvittonDbContext.ConnectionStringName;

    public KvittonDbContext CreateDbContext(string[] args)
    {
        var configuration = BuildConfiguration();

        var connectionString = configuration.GetConnectionString(ConnectionStringName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"No connection string was found under 'ConnectionStrings:{ConnectionStringName}'. " +
                "Set it in backend/src/Kvitton.Api/appsettings.Development.json for local work, " +
                "or supply the ConnectionStrings__Kvitton environment variable. Note that EF " +
                "commands must pass --startup-project backend/src/Kvitton.Api, because that is " +
                "where the configuration files live.");
        }

        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new KvittonDbContext(options);
    }

    private static IConfiguration BuildConfiguration()
    {
        var environment =
            Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? "Development";

        return new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile($"appsettings.{environment}.json", optional: true)
            .AddEnvironmentVariables()
            .Build();
    }
}
