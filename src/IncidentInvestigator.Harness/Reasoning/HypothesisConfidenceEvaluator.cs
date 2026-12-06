using IncidentInvestigator.Domain.Evidence.Enums;
using IncidentInvestigator.Domain.Hypotheses.Enums;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;

namespace IncidentInvestigator.Harness.Reasoning;

/// <summary>
/// Rule-based, explainable confidence: weighs corroboration across independent sources, freshness, contradictions,
/// competing hypotheses and telemetry gaps. It never emits numeric probabilities.
/// </summary>
public sealed class HypothesisConfidenceEvaluator : IHypothesisConfidenceEvaluator
{
    public ConfidenceAssessment Evaluate(Hypothesis h, IReadOnlyList<Hypothesis> all, IReadOnlyList<Evidence> evidence,
        CorrelationResult correlation, DateTimeOffset now)
    {
        var byId = evidence.ToDictionary(e => e.Id.Value, StringComparer.OrdinalIgnoreCase);
        var supporting = h.SupportingEvidenceIds.Select(i => byId.GetValueOrDefault(i.Value)).OfType<Evidence>().ToList();
        var contradicting = h.ContradictingEvidenceIds.Select(i => byId.GetValueOrDefault(i.Value)).OfType<Evidence>().ToList();
        var reasons = new List<string>();

        if (supporting.Count == 0)
            return new ConfidenceAssessment(ConfidenceLevel.Low, "No valid supporting evidence is cited.");

        var sources = supporting.Select(s => s.Source).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var fresh = supporting.Count(s => now - s.ObservedAt <= TimeSpan.FromDays(7));
        var level = ConfidenceLevel.Low;
        if (supporting.Count >= 2 && sources >= 2) level = ConfidenceLevel.Medium;
        if (supporting.Count >= 3 && sources >= 2) level = ConfidenceLevel.High;
        reasons.Add($"{supporting.Count} supporting item(s) from {sources} independent source(s)");

        if (fresh < supporting.Count) { level = Cap(level, ConfidenceLevel.Medium); reasons.Add($"{supporting.Count - fresh} supporting item(s) are stale"); }

        if (contradicting.Count > 0)
        {
            level = contradicting.Count >= supporting.Count ? ConfidenceLevel.Low : Cap(level, ConfidenceLevel.Medium);
            reasons.Add($"{contradicting.Count} contradicting item(s) are unresolved");
        }

        var conflictingIds = correlation.Conflicts.SelectMany(c => c.EvidenceIds).ToHashSet();
        if (supporting.Any(s => conflictingIds.Contains(s.Id)))
        { level = Cap(level, ConfidenceLevel.Medium); reasons.Add("some supporting evidence conflicts with other observations"); }

        var competitors = all.Where(o => o.Id != h.Id && o.Status != HypothesisStatus.Refuted
            && o.SupportingEvidenceIds.Count >= h.SupportingEvidenceIds.Count && o.SupportingEvidenceIds.Count > 0).ToList();
        if (competitors.Count > 0)
        { level = Cap(level, ConfidenceLevel.Medium); reasons.Add($"{competitors.Count} alternative explanation(s) are equally or better supported"); }

        if (h.MissingEvidence.Count > 0)
        { level = Cap(level, ConfidenceLevel.Medium); reasons.Add("verification is incomplete (" + string.Join("; ", h.MissingEvidence.Take(2)) + ")"); }

        if (correlation.Critical.Count > 0 && level > ConfidenceLevel.Low)
        { level = (ConfidenceLevel)((int)level - 1); reasons.Add("telemetry is incomplete"); }

        if (supporting.All(s => s.Type == EvidenceType.Deployment))
        { level = Cap(level, ConfidenceLevel.Low); reasons.Add("only temporal deployment evidence supports it (correlation is not causation)"); }

        return new ConfidenceAssessment(level, string.Join("; ", reasons) + ".");
    }

    private static ConfidenceLevel Cap(ConfidenceLevel l, ConfidenceLevel max) => l > max ? max : l;
}
