namespace Kvitton.Infrastructure.Tests.Database;

[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresSqlServerFactAttribute : FactAttribute
{
    public RequiresSqlServerFactAttribute()
    {
        if (!SqlServerTestServer.IsAvailable)
        {
            Skip = SqlServerTestServer.UnavailableReason;
        }
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresSqlServerTheoryAttribute : TheoryAttribute
{
    public RequiresSqlServerTheoryAttribute()
    {
        if (!SqlServerTestServer.IsAvailable)
        {
            Skip = SqlServerTestServer.UnavailableReason;
        }
    }
}
