namespace IncidentInvestigator.ArchTests;

/// <summary>Project references are compiled into assembly references; these pin the allowed graph (same shape as EmployerManagement).</summary>
public class ProjectReferenceTests
{
    [Fact] public void Domain_HasNoProjectReferences() => Assert.Empty(AssemblyReference.ProjectReferences(AssemblyReference.Domain));

    [Fact] public void DomainMessages_HasNoProjectReferences() => Assert.Empty(AssemblyReference.ProjectReferences(AssemblyReference.DomainMessages));

    [Fact] public void Application_ReferencesOnlyDomain() =>
        Assert.Equal(["IncidentInvestigator.Domain"], AssemblyReference.ProjectReferences(AssemblyReference.Application));

    [Fact] public void Infrastructure_ReferencesOnlyTheDomainLayer()
    {
        string[] allowed = ["IncidentInvestigator.Domain", "IncidentInvestigator.Domain.Messages"];
        Assert.All(AssemblyReference.ProjectReferences(AssemblyReference.DataAccess), r => Assert.Contains(r, allowed));
        Assert.All(AssemblyReference.ProjectReferences(AssemblyReference.External), r => Assert.Contains(r, allowed));
    }

    [Fact] public void Api_ReferencesOnlyComposition()
    {
        var refs = AssemblyReference.ProjectReferences(AssemblyReference.Api);
        Assert.DoesNotContain(refs, r => r.StartsWith("IncidentInvestigator.Infrastructure"));
        Assert.Contains("IncidentInvestigator.Composition", refs);
    }
}
