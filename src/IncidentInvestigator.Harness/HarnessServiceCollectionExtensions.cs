using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Application.Policies;
using IncidentInvestigator.Harness.ContextManagement;
using IncidentInvestigator.Harness.Orchestration;
using IncidentInvestigator.Harness.Reasoning;
using IncidentInvestigator.Harness.ToolExecution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IncidentInvestigator.Harness;

public static class HarnessServiceCollectionExtensions
{
    /// <summary>Registers the harness. Requires IChatClient, IInvestigatorUnitOfWork (scoped) and IInvestigationTool implementations from elsewhere.</summary>
    public static IServiceCollection AddInvestigationHarness(this IServiceCollection services, InvestigationExecutionPolicy? policy = null)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(policy ?? new InvestigationExecutionPolicy());
        services.TryAddSingleton<PromptCatalog>(_ => new PromptCatalog());
        services.AddSingleton<IToolRegistry, ToolRegistry>();
        services.AddScoped<IToolExecutor, InvestigationToolExecutor>();
        services.AddSingleton<IInvestigationContextManager, InvestigationContextManager>();
        services.AddSingleton<IEvidenceCorrelator, EvidenceCorrelator>();
        services.AddSingleton<IHypothesisConfidenceEvaluator, HypothesisConfidenceEvaluator>();
        services.AddSingleton<IEvidenceValidator, EvidenceValidator>();
        services.AddSingleton<IIncidentReportGenerator, IncidentReportGenerator>();
        services.AddScoped<IInvestigationOrchestrator, InvestigationOrchestrator>();
        return services;
    }
}
