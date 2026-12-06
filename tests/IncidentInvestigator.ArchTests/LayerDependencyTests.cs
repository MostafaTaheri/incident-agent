using System.Reflection;
using NetArchTest.Rules;

namespace IncidentInvestigator.ArchTests;

public class LayerDependencyTests
{
    private const string Root = "IncidentInvestigator";

    private static void AssertNoDependency(Assembly from, params string[] forbidden)
    {
        var result = Types.InAssembly(from).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
        Assert.True(result.IsSuccessful,
            $"{from.GetName().Name} must not depend on {string.Join(", ", forbidden)}. Violating types:{Environment.NewLine}{string.Join(Environment.NewLine, result.FailingTypeNames ?? [])}");
    }

    [Fact] public void Domain_ShouldNot_DependOnOtherLayers() =>
        AssertNoDependency(AssemblyReference.Domain, $"{Root}.Application", $"{Root}.Harness", $"{Root}.Infrastructure", $"{Root}.Composition", $"{Root}.Api",
            "Microsoft.Extensions", "Microsoft.EntityFrameworkCore");

    [Fact] public void DomainMessages_ShouldNot_DependOnOtherLayers() =>
        AssertNoDependency(AssemblyReference.DomainMessages, $"{Root}.Application", $"{Root}.Harness", $"{Root}.Infrastructure", $"{Root}.Composition", $"{Root}.Api");

    [Fact] public void Application_ShouldNot_DependOnHarnessInfrastructureOrApi() =>
        AssertNoDependency(AssemblyReference.Application, $"{Root}.Harness", $"{Root}.Infrastructure", $"{Root}.Composition", $"{Root}.Api",
            "Microsoft.Extensions.AI", "Microsoft.EntityFrameworkCore");

    [Fact] public void Harness_ShouldNot_DependOnInfrastructureOrApi() =>
        AssertNoDependency(AssemblyReference.Harness, $"{Root}.Infrastructure", $"{Root}.Composition", $"{Root}.Api", "Microsoft.EntityFrameworkCore");

    [Fact] public void Infrastructure_ShouldNot_DependOnApplicationHarnessOrApi()
    {
        foreach (var a in new[] { AssemblyReference.DataAccess, AssemblyReference.External })
            AssertNoDependency(a, $"{Root}.Application", $"{Root}.Harness", $"{Root}.Composition", $"{Root}.Api");
    }

    [Fact] public void DataAccess_ShouldNot_DependOnExternal() =>
        AssertNoDependency(AssemblyReference.DataAccess, $"{Root}.Infrastructure.External");

    [Fact] public void External_ShouldNot_DependOnDataAccess() =>
        AssertNoDependency(AssemblyReference.External, $"{Root}.Infrastructure.DataAccess");
}
