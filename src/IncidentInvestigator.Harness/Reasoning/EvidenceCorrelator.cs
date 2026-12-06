using IncidentInvestigator.Domain.Evidence.Enums;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using System.Text.RegularExpressions;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Investigations;

namespace IncidentInvestigator.Harness.Reasoning;

/// <summary>Deterministic correlation. Temporal proximity is reported but never claimed as causation.</summary>
public sealed partial class EvidenceCorrelator : IEvidenceCorrelator
{
    private static readonly TimeSpan OnsetWindow = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan DeployWindow = TimeSpan.FromMinutes(45);

    public CorrelationResult Correlate(InvestigationScope scope, DateTimeOffset onset, IReadOnlyList<Evidence> evidence,
        IReadOnlyCollection<string>? emptySources = null)
    {
        var correlations = new List<EvidenceCorrelation>();
        var conflicts = new List<EvidenceConflict>();
        var missing = new List<string>();
        var critical = new List<string>();

        // By service
        foreach (var g in evidence.GroupBy(e => e.ServiceName, StringComparer.OrdinalIgnoreCase).Where(g => g.Select(e => e.Source).Distinct().Count() >= 2))
            correlations.Add(new EvidenceCorrelation(CorrelationKind.SameService, g.Select(e => e.Id).ToList(),
                $"{g.Count()} evidence items from {g.Select(e => e.Source).Distinct().Count()} sources concern service {g.Key}."));

        // By trace / correlation id
        foreach (var g in evidence.Where(e => !string.IsNullOrWhiteSpace(e.CorrelationId)).GroupBy(e => e.CorrelationId!).Where(g => g.Count() >= 2))
            correlations.Add(new EvidenceCorrelation(CorrelationKind.SharedCorrelationId, g.Select(e => e.Id).ToList(),
                $"{g.Count()} items share correlation id {g.Key}."));

        // Temporal proximity to onset, from independent sources
        var nearOnset = evidence.Where(e => (e.ObservedAt - onset).Duration() <= OnsetWindow).ToList();
        if (nearOnset.Select(e => e.Source).Distinct().Count() >= 2)
            correlations.Add(new EvidenceCorrelation(CorrelationKind.TemporalProximity, nearOnset.Select(e => e.Id).ToList(),
                $"{nearOnset.Count} items from {nearOnset.Select(e => e.Source).Distinct().Count()} sources occurred within {OnsetWindow.TotalMinutes:0} minutes of incident onset. Timing alone does not establish causation."));

        // Deployment → onset
        foreach (var d in evidence.Where(e => e.Type == EvidenceType.Deployment && e.ObservedAt <= onset + TimeSpan.FromMinutes(2) && onset - e.ObservedAt <= DeployWindow))
            correlations.Add(new EvidenceCorrelation(CorrelationKind.DeploymentOnset, [d.Id],
                $"A deployment ({d.ServiceName}) occurred {(onset - d.ObservedAt).TotalMinutes:0} minutes before incident onset. This is temporal correlation only; it needs supporting evidence (errors, diffs) to be a cause."));

        // Exceptions ↔ metric anomalies
        var anomalies = evidence.Where(e => e.Type == EvidenceType.Metric && AnomalyWords().IsMatch(e.Description)).ToList();
        foreach (var ex in evidence.Where(e => e.Type == EvidenceType.Exception))
        {
            var near = anomalies.Where(a => (a.ObservedAt - ex.ObservedAt).Duration() <= OnsetWindow).Select(a => a.Id).ToList();
            if (near.Count > 0)
                correlations.Add(new EvidenceCorrelation(CorrelationKind.ExceptionMetricAnomaly, [ex.Id, .. near],
                    "Exceptions coincide with an anomalous metric; the exception may explain the anomaly or both may share a cause."));
        }

        // Dependency failures
        var deps = evidence.Where(e => e.Type == EvidenceType.DependencyObservation && FailureWords().IsMatch(e.Description)).ToList();
        if (deps.Count > 0)
            correlations.Add(new EvidenceCorrelation(CorrelationKind.DependencyFailure, deps.Select(e => e.Id).ToList(),
                $"{deps.Count} downstream dependency observation(s) report failures."));

        // Baseline comparison
        var baseline = evidence.Where(e => e.Type == EvidenceType.Metric && e.Description.Contains("baseline", StringComparison.OrdinalIgnoreCase)).ToList();
        if (baseline.Count > 0)
            correlations.Add(new EvidenceCorrelation(CorrelationKind.BaselineDeviation, baseline.Select(e => e.Id).ToList(),
                "Metrics were compared against a historical baseline."));

        // Conflicts: healthy-sounding vs unhealthy-sounding observations for the same service and type
        foreach (var g in evidence.GroupBy(e => (e.ServiceName.ToLowerInvariant(), e.Type)))
        {
            var healthy = g.Where(e => HealthyWords().IsMatch(e.Description) && !FailureWords().IsMatch(e.Description)).ToList();
            var unhealthy = g.Where(e => FailureWords().IsMatch(e.Description) && !HealthyWords().IsMatch(e.Description)).ToList();
            foreach (var h in healthy.Take(2))
                foreach (var u in unhealthy.Take(2).Where(u => (u.ObservedAt - h.ObservedAt).Duration() <= TimeSpan.FromMinutes(15)))
                    conflicts.Add(new EvidenceConflict([h.Id, u.Id],
                        $"{g.Key.Item1} {g.Key.Item2}: one observation reports healthy behaviour ({h.Id}) while another reports problems ({u.Id}) at nearly the same time."));
        }

        // Missing telemetry
        var types = evidence.Where(e => scope.IncludesService(e.ServiceName)).Select(e => e.Type).ToHashSet();
        void Gap(string text) { missing.Add(text); critical.Add(text); }
        if (!types.Contains(EvidenceType.Log)) Gap($"No log evidence for {scope.ServiceName} in the investigation window.");
        if (!types.Contains(EvidenceType.Metric)) Gap($"No metric evidence for {scope.ServiceName} in the investigation window.");
        if (!evidence.Any(e => (e.ObservedAt - onset).Duration() <= OnsetWindow))
            Gap("No evidence was observed around the incident onset time.");
        foreach (var s in emptySources ?? [])
            missing.Add($"Tool {s} returned no data; the corresponding telemetry may be missing or unavailable.");

        return new CorrelationResult(correlations, conflicts, missing.Distinct().ToList(), critical.Distinct().ToList());
    }

    [GeneratedRegex(@"\b(elevated|spike|spiked|anomal\w+|above baseline|increase[ds]?|degraded|exceed\w*|saturat\w+|high(er)?)\b", RegexOptions.IgnoreCase)] private static partial Regex AnomalyWords();
    [GeneratedRegex(@"\b(timeout|timed out|refused|unavailable|failed|failure|failing|error|exhaust\w+|5\d\d|unhealthy|down|oomkilled|crashloop\w*|backlog|deadlock\w*|blocked|throttl\w+|rate.?limit\w*)\b", RegexOptions.IgnoreCase)] private static partial Regex FailureWords();
    [GeneratedRegex(@"\b(healthy|normal|nominal|no errors?|within (normal|expected|baseline)|operating normally|stable|ok)\b", RegexOptions.IgnoreCase)] private static partial Regex HealthyWords();
}
