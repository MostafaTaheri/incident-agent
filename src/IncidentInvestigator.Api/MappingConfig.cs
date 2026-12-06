using IncidentInvestigator.Api.Models.Responses.Investigations;
using IncidentInvestigator.Application.Features.Investigations.GetEvidence;
using IncidentInvestigator.Application.Features.Investigations.GetHypotheses;
using IncidentInvestigator.Application.Features.Investigations.GetInvestigation;
using Mapster;

namespace IncidentInvestigator.Api;

/// <summary>Application Result → Response mappings.</summary>
public sealed class MappingConfig : IRegister
{
    public const string RouteBase = "/api/v1/investigations";

    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<InvestigationResult, InvestigationDetailResponse>().MapWith(r => ToDetail(r));
        config.NewConfig<EvidenceItem, EvidenceDetailResponse>().MapWith(e => new EvidenceDetailResponse(e.Id, e.Source, e.Type, e.ServiceName,
            e.ObservedAt, e.CollectedAt, e.Description, e.SourceReference, e.CorrelationId));
        config.NewConfig<HypothesisItem, HypothesisDetailResponse>().MapWith(h => new HypothesisDetailResponse(h.Id, h.Description, h.ConfidenceLevel,
            h.Status, h.SupportingEvidenceIds, h.ContradictingEvidenceIds, h.MissingEvidence));
        config.NewConfig<GetEvidenceResult, GetEvidenceDetailResponse>().MapWith(r => new GetEvidenceDetailResponse(r.Items.Select(i => i.Adapt<EvidenceDetailResponse>()).ToList()));
        config.NewConfig<GetHypothesesResult, GetHypothesesDetailResponse>().MapWith(r => new GetHypothesesDetailResponse(r.Items.Select(i => i.Adapt<HypothesisDetailResponse>()).ToList()));
    }

    private static InvestigationDetailResponse ToDetail(InvestigationResult r) => new(
        r.Id, r.Status, r.IsTerminal, r.Title, r.ServiceName, r.Environment, r.From, r.To, r.CreatedAt, r.StartedAt, r.CompletedAt, r.TerminationReason,
        new StatisticsDetailResponse(r.Statistics.Iterations, r.Statistics.ModelRequests, r.Statistics.ToolCalls, r.Statistics.RejectedToolCalls,
            r.Statistics.InputTokens, r.Statistics.OutputTokens, r.Statistics.EstimatedCostUsd, r.Statistics.DurationSeconds),
        new Dictionary<string, string>
        {
            ["self"] = $"{RouteBase}/{r.Id}", ["evidence"] = $"{RouteBase}/{r.Id}/evidence",
            ["hypotheses"] = $"{RouteBase}/{r.Id}/hypotheses", ["report"] = $"{RouteBase}/{r.Id}/report",
            ["cancel"] = $"{RouteBase}/{r.Id}/cancel"
        });
}
