using Microsoft.EntityFrameworkCore;
using NetArchTest.Rules;

namespace IncidentInvestigator.ArchTests;

public class InfrastructureLayerTests
{
    [Fact]
    public void OptionsClasses_ShouldResideIn_OptionsNamespace_AndDeclareASection()
    {
        foreach (var asm in new[] { AssemblyReference.External, AssemblyReference.DataAccess })
        {
            var options = asm.GetTypes().Where(t => t.IsClass && t.Name.EndsWith("Options") && t.GetField("Section") is not null).ToList();
            Assert.NotEmpty(options);
            Assert.All(options, t => Assert.EndsWith(".Options", t.Namespace));
        }
    }

    [Fact]
    public void Repositories_ShouldBeNamed_AndLiveIn_TheirFeatureFolder()
    {
        // Mirrors the Domain aggregate folders: DataAccess.Investigations.InvestigationRepository, DataAccess.Evidence.EvidenceRepository, ...
        var result = Types.InAssembly(AssemblyReference.DataAccess).That().AreClasses().And().HaveNameEndingWith("Repository")
            .Should().ResideInNamespaceStartingWith("IncidentInvestigator.Infrastructure.DataAccess.").GetResult();
        Assert.True(result.IsSuccessful, string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    [Fact]
    public void EveryDomainRepositoryInterface_HasAnImplementation_InDataAccess()
    {
        var interfaces = AssemblyReference.Domain.GetTypes().Where(t => t.IsInterface && t.Name.StartsWith("I") && t.Name.EndsWith("Repository")).ToList();
        Assert.NotEmpty(interfaces);
        var implementations = AssemblyReference.DataAccess.GetTypes().Where(t => t.IsClass && !t.IsAbstract).ToList();
        Assert.All(interfaces, i => Assert.Contains(implementations, c => i.IsAssignableFrom(c)));
    }

    [Fact]
    public void EntityConfigurations_ShouldImplement_IEntityTypeConfiguration()
    {
        var configurations = AssemblyReference.DataAccess.GetTypes().Where(t => t.IsClass && !t.IsAbstract && t.Name.EndsWith("EntityConfiguration")).ToList();
        Assert.NotEmpty(configurations);
        Assert.All(configurations, t => Assert.Contains(t.GetInterfaces(), i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>)));
    }

    [Fact]
    public void ConcreteBusinessRules_ShouldInherit_BaseBusinessRule()
    {
        var result = Types.InAssembly(AssemblyReference.Domain).That().ImplementInterface(typeof(IncidentInvestigator.Domain.Abstractions.IBusinessRule)).And().AreNotAbstract()
            .Should().Inherit(typeof(IncidentInvestigator.Domain.Abstractions.BaseBusinessRule)).GetResult();
        Assert.True(result.IsSuccessful, string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    [Fact]
    public void AggregateRoots_ShouldBeEntities()
    {
        var roots = AssemblyReference.Domain.GetTypes().Where(t => t.IsClass && typeof(IncidentInvestigator.Domain.Abstractions.IAggregateRoot).IsAssignableFrom(t)).ToList();
        Assert.NotEmpty(roots);
        Assert.All(roots, t => Assert.True(IsEntity(t), $"{t.Name} must derive from Entity<TId>."));

        static bool IsEntity(Type t)
        {
            for (var b = t.BaseType; b is not null; b = b.BaseType)
                if (b.IsGenericType && b.GetGenericTypeDefinition() == typeof(IncidentInvestigator.Domain.Abstractions.Entity<>)) return true;
            return false;
        }
    }
}
