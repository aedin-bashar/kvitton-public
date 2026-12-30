using System.Runtime.InteropServices;

namespace Kvitton.Infrastructure.Tests.Database;

internal enum SqlServerTestSource
{
    None = 0,

    Environment = 1,

    Docker = 2,
}

internal static class SqlServerTestServer
{
    internal const string ConnectionStringVariable = "KVITTON_TEST_SQLSERVER";

    private static readonly Lazy<Probe> Resolved = new(Look, isThreadSafe: true);

    internal static SqlServerTestSource Source => Resolved.Value.Source;

    internal static bool IsAvailable => Source is not SqlServerTestSource.None;

    internal static string? EnvironmentConnectionString => Resolved.Value.ConnectionString;

    internal static string UnavailableReason =>
        $"No SQL Server is reachable. Set {ConnectionStringVariable} to a connection string, "
        + "or start Docker so Testcontainers can bring one up. See docs/development.md, "
        + "\"Tests that need a database\".";

    private static Probe Look()
    {
        var configured = System.Environment.GetEnvironmentVariable(ConnectionStringVariable);

        if (!string.IsNullOrWhiteSpace(configured))
        {
            return new Probe(SqlServerTestSource.Environment, configured);
        }

        return DockerEndpointExists()
            ? new Probe(SqlServerTestSource.Docker, ConnectionString: null)
            : new Probe(SqlServerTestSource.None, ConnectionString: null);
    }

    private static bool DockerEndpointExists()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("DOCKER_HOST")))
            {
                return true;
            }

            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return File.Exists("/var/run/docker.sock");
            }

            return Directory
                .EnumerateFiles(@"\\.\pipe\")
                .Any(pipe => pipe.EndsWith("docker_engine", StringComparison.OrdinalIgnoreCase));
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private sealed record Probe(SqlServerTestSource Source, string? ConnectionString);
}
