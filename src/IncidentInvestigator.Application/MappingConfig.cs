using IncidentInvestigator.Application.Features.Investigations.GetEvidence;
using IncidentInvestigator.Application.Features.Investigations.GetHypotheses;
using IncidentInvestigator.Application.Features.Investigations.GetInvestigation;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using Mapster;

namespace IncidentInvestigator.Application;

/// <summary>Domain → Result mappings. Explicit, so a renamed domain member fails at compile time.</summary>
public sealed class MappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Investigation, InvestigationResult>().MapWith(i => ToResult(i));
        config.NewConfig<Evidence, EvidenceItem>().MapWith(e => ToItem(e));
        config.NewConfig<Hypothesis, HypothesisItem>().MapWith(h => ToItem(h));
    }

    private static InvestigationResult ToResult(Investigation i) => new(
        i.Id.Value, i.Status.ToString(), i.IsTerminal, i.Incident.Title, i.Scope.ServiceName, i.Scope.Environment, i.Scope.From, i.Scope.To,
        i.CreatedAt, i.StartedAt, i.CompletedAt, i.TerminationReason,
        new StatisticsResult(i.Statistics.Iterations, i.Statistics.ModelRequests, i.Statistics.ToolCalls, i.Statistics.RejectedToolCalls,
            i.Statistics.InputTokens, i.Statistics.OutputTokens, i.Statistics.EstimatedCostUsd, i.Statistics.Duration.TotalSeconds));

    private static EvidenceItem ToItem(Evidence e) => new(e.Id.Value, e.Source, e.Type.ToString(), e.ServiceName, e.ObservedAt, e.CollectedAt,
        e.Description, e.SourceReference, e.CorrelationId);

    private static HypothesisItem ToItem(Hypothesis h) => new(h.Id.Value, h.Description, h.ConfidenceLevel.ToString(), h.Status.ToString(),
        h.SupportingEvidenceIds.Select(e => e.Value).ToList(), h.ContradictingEvidenceIds.Select(e => e.Value).ToList(), h.MissingEvidence.ToList());
}
