using System.Reflection;

namespace IncidentInvestigator.ArchTests;

internal static class AssemblyReference
{
    public static readonly Assembly Domain = typeof(IncidentInvestigator.Domain.Investigations.Investigation).Assembly;
    public static readonly Assembly DomainMessages = typeof(IncidentInvestigator.Domain.Messages.ILogSource).Assembly;
    public static readonly Assembly Application = typeof(IncidentInvestigator.Application.Abstractions.IToolExecutor).Assembly;
    public static readonly Assembly Harness = typeof(IncidentInvestigator.Harness.Orchestration.InvestigationOrchestrator).Assembly;
    public static readonly Assembly DataAccess = typeof(IncidentInvestigator.Infrastructure.DataAccess.InvestigatorDbContext).Assembly;
    public static readonly Assembly External = typeof(IncidentInvestigator.Infrastructure.External.Options.AiOptions).Assembly;
    public static readonly Assembly Composition = typeof(IncidentInvestigator.Composition.ServiceCollectionExtensions).Assembly;
    public static readonly Assembly Api = typeof(Program).Assembly;

    public static string[] ProjectReferences(Assembly a) =>
        a.GetReferencedAssemblies().Select(r => r.Name!).Where(n => n.StartsWith("IncidentInvestigator.")).Distinct().Order().ToArray();
}
