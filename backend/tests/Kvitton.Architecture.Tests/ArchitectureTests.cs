using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using NetArchTest.Rules;

namespace Kvitton.Architecture.Tests;

public class ArchitectureTests
{
    private const string DomainAssemblyName = "Kvitton.Domain";
    private const string ApplicationAssemblyName = "Kvitton.Application";
    private const string InfrastructureAssemblyName = "Kvitton.Infrastructure";
    private const string ApiAssemblyName = "Kvitton.Api";

    private static readonly string[] EfCore = ["Microsoft.EntityFrameworkCore"];
    private static readonly string[] AzureSdks = ["Azure", "Microsoft.Azure"];
    private static readonly string[] AspNetCoreAndIdentity = ["Microsoft.AspNetCore"];

    private static Assembly Domain => Assembly.Load(DomainAssemblyName);
    private static Assembly Application => Assembly.Load(ApplicationAssemblyName);
    private static Assembly Infrastructure => Assembly.Load(InfrastructureAssemblyName);
    private static Assembly Api => Assembly.Load(ApiAssemblyName);

    [Fact]
    public void Domain_references_no_other_kvitton_project()
    {
        Types.InAssembly(Domain)
            .Should()
            .NotHaveDependencyOnAny(ApplicationAssemblyName, InfrastructureAssemblyName, ApiAssemblyName)
            .GetResult()
            .ShouldPass();
    }

    [Fact]
    public void Domain_does_not_reference_ef_core()
    {
        Types.InAssembly(Domain)
            .Should()
            .NotHaveDependencyOnAny(EfCore)
            .GetResult()
            .ShouldPass();
    }

    [Fact]
    public void Domain_does_not_reference_azure_sdks()
    {
        Types.InAssembly(Domain)
            .Should()
            .NotHaveDependencyOnAny(AzureSdks)
            .GetResult()
            .ShouldPass();
    }

    [Fact]
    public void Domain_does_not_reference_aspnetcore_or_identity()
    {
        Types.InAssembly(Domain)
            .Should()
            .NotHaveDependencyOnAny(AspNetCoreAndIdentity)
            .GetResult()
            .ShouldPass();
    }

    [Fact]
    public void Application_references_only_domain()
    {
        Types.InAssembly(Application)
            .Should()
            .NotHaveDependencyOnAny(InfrastructureAssemblyName, ApiAssemblyName)
            .GetResult()
            .ShouldPass();
    }

    [Fact]
    public void Application_does_not_reference_ef_core()
    {
        Types.InAssembly(Application)
            .Should()
            .NotHaveDependencyOnAny(EfCore)
            .GetResult()
            .ShouldPass();
    }

    [Fact]
    public void Application_does_not_reference_azure_sdks()
    {
        Types.InAssembly(Application)
            .Should()
            .NotHaveDependencyOnAny(AzureSdks)
            .GetResult()
            .ShouldPass();
    }

    [Fact]
    public void Application_does_not_reference_aspnetcore_or_identity()
    {
        Types.InAssembly(Application)
            .Should()
            .NotHaveDependencyOnAny(AspNetCoreAndIdentity)
            .GetResult()
            .ShouldPass();
    }

    [Fact]
    public void Infrastructure_does_not_reference_api()
    {
        Types.InAssembly(Infrastructure)
            .Should()
            .NotHaveDependencyOn(ApiAssemblyName)
            .GetResult()
            .ShouldPass();
    }

    [Fact]
    public void Api_does_not_reference_ef_core_or_azure_sdks()
    {
        Types.InAssembly(Api)
            .Should()
            .NotHaveDependencyOnAny([.. EfCore, .. AzureSdks])
            .GetResult()
            .ShouldPass();
    }

    [Fact]
    public void Harness_detects_a_real_violation()
    {
        var result = Types.InAssembly(typeof(DeliberateViolation).Assembly)
            .That()
            .HaveName(nameof(DeliberateViolation))
            .Should()
            .NotHaveDependencyOn("System.Text.Json")
            .GetResult();

        result.IsSuccessful.Should().BeFalse(
            "DeliberateViolation depends on System.Text.Json, so NetArchTest must flag it. " +
            "If this test passes, the architecture rules above are not being enforced.");
    }
}

internal sealed class DeliberateViolation
{
    public static string Serialise(object value) => JsonSerializer.Serialize(value);
}

internal static class TestResultExtensions
{
    public static void ShouldPass(this TestResult result)
    {
        var offenders = result.FailingTypes is null
            ? "none reported"
            : string.Join(", ", result.FailingTypes.Select(t => t.FullName));

        result.IsSuccessful.Should().BeTrue(
            "the architecture rule must hold, but these types violate it: {0}", offenders);
    }
}
