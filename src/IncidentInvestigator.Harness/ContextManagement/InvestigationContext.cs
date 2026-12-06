using IncidentInvestigator.Domain.Incidents.ValueObjects;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using IncidentInvestigator.Domain.ToolAudits.Enums;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using Microsoft.Extensions.AI;

namespace IncidentInvestigator.Harness.ContextManagement;

public sealed record ExecutedToolCall(string Tool, string Arguments, ToolExecutionStatus Status, IReadOnlyList<EvidenceId> EvidenceIds);

public sealed record ConclusionRecord(string Outcome, string Summary, IReadOnlyList<string> SummaryEvidenceIds, IReadOnlyList<ReportRecommendationInput> Recommendations);

/// <summary>All state the model sees or the harness reasons over for exactly one investigation.</summary>
public sealed class InvestigationContext
{
    private readonly List<ChatMessage> _messages = [];
    private readonly Dictionary<string, Evidence> _evidence = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _evidenceOrder = [];
    private readonly List<Hypothesis> _hypotheses = [];
    private readonly List<ExecutedToolCall> _executed = [];

    public InvestigationContext(Investigation investigation)
    {
        InvestigationId = investigation.Id;
        Scope = investigation.Scope;
        Incident = investigation.Incident;
    }

    public InvestigationId InvestigationId { get; }
    public InvestigationScope Scope { get; }
    public Domain.Incidents.ValueObjects.Incident Incident { get; }
    public IList<ChatMessage> Messages => _messages;
    public IReadOnlyList<Evidence> Evidence => _evidenceOrder.Select(i => _evidence[i]).ToList();
    public IReadOnlyList<Hypothesis> Hypotheses => _hypotheses;
    public IReadOnlyList<ExecutedToolCall> ExecutedTools => _executed;
    public ConclusionRecord? Conclusion { get; set; }
    public int CompactionCount { get; set; }
    public List<IncidentInvestigator.Application.Abstractions.ValidationIssue> ClaimIssues { get; } = [];

    public bool TryAddEvidencePublic(Evidence e) => TryAddEvidence(e);
    public void AddExecutedPublic(ExecutedToolCall call) => AddExecuted(call);
    public void AddHypothesisPublic(Hypothesis h) => AddHypothesis(h);

    private bool TryAddEvidence(Evidence e)
    {
        if (e.InvestigationId != InvestigationId)
            throw new InvalidOperationException("Evidence from another investigation cannot enter this context.");
        if (_evidence.ContainsKey(e.Id.Value)) return false;
        _evidence[e.Id.Value] = e;
        _evidenceOrder.Add(e.Id.Value);
        return true;
    }

    public bool TryGetEvidence(string id, out Evidence evidence) => _evidence.TryGetValue(id, out evidence!);
    private void AddExecuted(ExecutedToolCall call) => _executed.Add(call);
    public Hypothesis? FindHypothesis(string idOrDescription) =>
        _hypotheses.FirstOrDefault(h => string.Equals(h.Id.Value, idOrDescription, StringComparison.OrdinalIgnoreCase)
            || string.Equals(h.Description, idOrDescription, StringComparison.OrdinalIgnoreCase));
    private void AddHypothesis(Hypothesis h) => _hypotheses.Add(h);
    public string NextHypothesisId() => $"H{_hypotheses.Count + 1}";
}
