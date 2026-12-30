using System.Reflection;
using FluentAssertions;

namespace Kvitton.Architecture.Tests;

public class ReceiptAnalysisIsolationTests
{
    private const string ContractNamespace = "Kvitton.Application.ReceiptAnalysis";

    private static readonly string[] KvittonAssemblies = ["Kvitton.Application", "Kvitton.Domain"];

    private static readonly string[] FrameworkAssemblies =
        ["System.Private.CoreLib", "netstandard", "mscorlib"];

    private static Assembly Application => Assembly.Load("Kvitton.Application");

    [Fact]
    public void The_provider_contract_names_only_kvitton_and_framework_types()
    {
        var offenders = ContractTypes()
            .SelectMany(type => PublicSurfaceOf(type).Select(used => (Owner: type, Used: used)))
            .Where(pair => !IsAllowed(pair.Used))
            .Select(pair =>
                $"{pair.Owner.Name} exposes {pair.Used.FullName} "
                + $"from {pair.Used.Assembly.GetName().Name}")
            .Distinct()
            .ToArray();

        offenders.Should().BeEmpty(
            "spec §11.3 requires the provider contract to be Kvitton-owned records and the "
            + "framework, so that no provider's vocabulary can reach Kvitton.Application: {0}",
            string.Join("; ", offenders));
    }

    [Fact]
    public void The_contract_namespace_is_populated_and_is_the_one_spec_11_3_describes()
    {
        var names = ContractTypes().Select(type => type.Name).ToArray();

        names.Should().Contain(
            [
                "IReceiptAnalyzer",
                "ReceiptAnalysisRequest",
                "ReceiptAnalysisResult",
                "ReceiptAnalysisOutcome",
                "ExtractedReceipt",
            ],
            "these are the types spec §11.3 names, and a rule over a namespace that no longer "
            + "holds them proves nothing");
    }

    [Fact]
    public void The_contract_carries_domain_values_rather_than_copies_of_them()
    {
        var domainTypes = ContractTypes()
            .SelectMany(PublicSurfaceOf)
            .Where(used => used.Assembly.GetName().Name == "Kvitton.Domain")
            .Select(used => used.Name)
            .Distinct()
            .ToArray();

        domainTypes.Should().Contain(
            ["Money", "MerchantName", "ExtractedField`1"],
            "spec §11.3's Kvitton-owned records are the Domain's own values — see the remarks on "
            + "ExtractedReceipt; a second money type or a second confidence wrapper beside them "
            + "would be two answers to spec §6.3");
    }

    private static IEnumerable<Type> ContractTypes() =>
        Application
            .GetExportedTypes()
            .Where(type => type.Namespace == ContractNamespace);

    private static IEnumerable<Type> PublicSurfaceOf(Type type)
    {
        const BindingFlags Surface =
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        var used = new List<Type>();

        if (type.BaseType is not null)
        {
            used.Add(type.BaseType);
        }

        used.AddRange(type.GetInterfaces());
        used.AddRange(type.GetProperties(Surface).Select(property => property.PropertyType));
        used.AddRange(type.GetFields(Surface).Select(field => field.FieldType));

        foreach (var method in type.GetMethods(Surface))
        {
            used.Add(method.ReturnType);
            used.AddRange(method.GetParameters().Select(parameter => parameter.ParameterType));
        }

        foreach (var constructor in type.GetConstructors(Surface))
        {
            used.AddRange(constructor.GetParameters().Select(parameter => parameter.ParameterType));
        }

        return used.SelectMany(Unwrap).Distinct();
    }

    private static IEnumerable<Type> Unwrap(Type type)
    {
        if (type.IsByRef || type.IsPointer || type.IsArray)
        {
            var element = type.GetElementType();

            return element is null ? [] : Unwrap(element);
        }

        if (!type.IsGenericType)
        {
            return [type];
        }

        return type
            .GetGenericArguments()
            .SelectMany(Unwrap)
            .Prepend(type.GetGenericTypeDefinition());
    }

    private static bool IsAllowed(Type type)
    {
        if (type.IsGenericParameter)
        {
            return true;
        }

        var assembly = type.Assembly.GetName().Name;

        if (assembly is null)
        {
            return false;
        }

        return KvittonAssemblies.Contains(assembly)
            || FrameworkAssemblies.Contains(assembly)
            || assembly.StartsWith("System.", StringComparison.Ordinal);
    }
}
