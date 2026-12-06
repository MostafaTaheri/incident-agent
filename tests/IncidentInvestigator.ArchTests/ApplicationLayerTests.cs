using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Application.Exceptions;
using NetArchTest.Rules;

namespace IncidentInvestigator.ArchTests;

public class ApplicationLayerTests
{
    [Fact]
    public void Validators_ShouldInherit_BaseBusinessValidator()
    {
        var result = Types.InAssembly(AssemblyReference.Application).That().HaveNameEndingWith("Validator").And().AreNotAbstract()
            .Should().Inherit(typeof(BaseBusinessValidator)).GetResult();
        Assert.True(result.IsSuccessful, string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Services_ShouldHaveMatchingInterface()
    {
        foreach (var t in AssemblyReference.Application.GetTypes().Where(t => t.IsClass && t.Namespace?.Contains(".Features.") == true && t.Name.EndsWith("Service")))
            Assert.Contains(t.GetInterfaces(), i => i.Name == "I" + t.Name);
    }

    [Fact]
    public void ServiceInterfaces_ShouldStartWithI()
    {
        foreach (var t in AssemblyReference.Application.GetTypes().Where(t => t.IsInterface && t.Namespace?.Contains(".Features.") == true && t.Name.EndsWith("Service")))
            Assert.StartsWith("I", t.Name);
    }

    [Fact]
    public void Services_ShouldLiveInTheirFeatureNamespace_AndBeSealed()
    {
        foreach (var t in AssemblyReference.Application.GetTypes().Where(t => t.IsClass && t.Namespace?.Contains(".Features.") == true && t.Name.EndsWith("Service")))
            Assert.True(t.IsSealed, $"{t.FullName} should be sealed");
    }

    [Fact]
    public void Exceptions_ShouldInherit_BaseException()
    {
        var result = Types.InAssembly(AssemblyReference.Application).That().HaveNameEndingWith("Exception").And().AreNotAbstract()
            .Should().Inherit(typeof(BaseException)).GetResult();
        Assert.True(result.IsSuccessful, string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Application_ShouldNot_DependOnAspNetCore()
    {
        var result = Types.InAssembly(AssemblyReference.Application).ShouldNot().HaveDependencyOn("Microsoft.AspNetCore").GetResult();
        Assert.True(result.IsSuccessful, string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Commands_AndQueries_ShouldLiveInFeatureNamespaces()
    {
        var result = Types.InAssembly(AssemblyReference.Application).That().HaveNameEndingWith("Command").Or().HaveNameEndingWith("Query")
            .Should().ResideInNamespaceContaining("IncidentInvestigator.Application.Features").GetResult();
        Assert.True(result.IsSuccessful, string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }
}
