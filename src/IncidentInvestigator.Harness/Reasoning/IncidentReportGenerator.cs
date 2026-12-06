using IncidentInvestigator.Domain.Evidence.Enums;
using IncidentInvestigator.Domain.Hypotheses.Enums;
using IncidentInvestigator.Domain.Incidents.ValueObjects;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.Reports;
using IncidentInvestigator.Harness.Guardrails;

namespace IncidentInvestigator.Harness.Reasoning;

public sealed class IncidentReportGenerator : IIncidentReportGenerator
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(), new EvidenceIdConverter(), new InvestigationIdConverter() }
    };

    public GeneratedReport Generate(ReportInput input, DateTimeOffset now)
    {
        var inv = input.Investigation;
        var evidenceById = input.Evidence.ToDictionary(e => e.Id.Value, StringComparer.OrdinalIgnoreCase);

        var hypotheses = input.Hypotheses
            .OrderBy(h => h.Status switch { HypothesisStatus.Supported => 0, HypothesisStatus.Investigating => 1, HypothesisStatus.Proposed => 2, HypothesisStatus.Inconclusive => 3, _ => 4 })
            .ThenByDescending(h => h.ConfidenceLevel)
            .Select(h => new ReportHypothesis(h.Id.Value, Redactor.Redact(h.Description), h.ConfidenceLevel, h.Status,
                Valid(h.SupportingEvidenceIds), Valid(h.ContradictingEvidenceIds), h.MissingEvidence.Select(Redactor.Redact).ToList(),
                input.Confidence.TryGetValue(h.Id, out var c) ? c.Rationale : "Not assessed."))
            .ToList();

        var cited = hypotheses.SelectMany(h => h.SupportingEvidenceIds.Concat(h.ContradictingEvidenceIds)).Distinct().ToList();
        var shownEvidence = (cited.Count > 0 ? cited.Select(i => evidenceById[i]) : input.Evidence.Take(30))
            .OrderBy(e => e.ObservedAt)
            .Select(e => new ReportEvidenceItem(e.Id.Value, e.Source, e.Type.ToString(), e.ServiceName, e.ObservedAt, e.Description))
            .ToList();

        var affected = new[] { inv.Scope.ServiceName }.Concat(inv.Scope.RelatedServices)
            .Concat(input.Evidence.Select(e => e.ServiceName)).Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var timeline = input.Evidence.OrderBy(e => e.ObservedAt).Take(40)
            .Select(e => new ReportTimelineEntry(e.ObservedAt, $"{e.Type} ({e.ServiceName}): {Truncate(e.Description, 160)}", [e.Id.Value]))
            .Prepend(new ReportTimelineEntry(inv.Incident.DetectedAt, $"Incident reported: {Redactor.Redact(inv.Incident.Title)}", []))
            .OrderBy(t => t.At).ToList();

        var symptoms = input.Evidence
            .Where(e => e.Type is EvidenceType.Exception or EvidenceType.Metric or EvidenceType.InfrastructureEvent or EvidenceType.DatabaseObservation or EvidenceType.DependencyObservation)
            .OrderBy(e => e.ObservedAt).Take(10)
            .Select(e => $"{Truncate(e.Description, 200)} [{e.Id.Value}]").ToList();
        symptoms.Insert(0, $"Reported: {Redactor.Redact(inv.Incident.Description.Length > 0 ? inv.Incident.Description : inv.Incident.Title)}");

        var recommendations = new List<ReportRecommendation>();
        foreach (var r in input.Recommendations)
        {
            var ids = r.EvidenceIds.Where(evidenceById.ContainsKey).ToList();
            recommendations.Add(new ReportRecommendation(Redactor.Redact(r.Action), r.Kind, ids));
        }
        foreach (var h in hypotheses.Where(h => h.Status != HypothesisStatus.Refuted))
            foreach (var m in h.MissingEvidence)
                recommendations.Add(new ReportRecommendation($"Verify {h.Id}: obtain {m}", "verification", h.SupportingEvidenceIds));

        var missing = hypotheses.SelectMany(h => h.MissingEvidence).Concat(input.Correlation.MissingTelemetry).Distinct().ToList();

        var leading = hypotheses.FirstOrDefault(h => h.Status == HypothesisStatus.Supported);
        var summary = BuildSummary(input, leading, inv);

        var report = new IncidentReport
        {
            InvestigationId = inv.Id,
            IsPartial = input.IsPartial,
            Outcome = inv.Status,
            GeneratedAt = now,
            ExecutiveSummary = summary,
            AffectedServices = affected,
            BusinessImpact = "Unknown. This investigation did not collect business-impact data (affected users, revenue, SLA breach). "
                             + $"Reported severity: {inv.Incident.Severity}.",
            InvestigationScope = $"Service {inv.Scope.ServiceName} in {inv.Scope.Environment}, {inv.Scope.From:u} to {inv.Scope.To:u}"
                                 + (inv.Scope.RelatedServices.Count > 0 ? $"; related: {string.Join(", ", inv.Scope.RelatedServices)}" : ""),
            Timeline = timeline,
            ObservedSymptoms = symptoms,
            SupportingEvidence = shownEvidence,
            RootCauseHypotheses = hypotheses,
            ConfidenceAssessment = BuildConfidence(leading, hypotheses, input),
            RecommendedActions = recommendations,
            MissingEvidence = missing,
            Statistics = inv.Statistics
        };
        return new GeneratedReport(report, RenderMarkdown(report), JsonSerializer.Serialize(report, JsonOptions));

        List<string> Valid(IEnumerable<IncidentInvestigator.Domain.EvidenceId> ids) =>
            ids.Select(i => i.Value).Where(evidenceById.ContainsKey).ToList();
    }

    private static string BuildSummary(ReportInput input, ReportHypothesis? leading, Investigation inv)
    {
        var sb = new StringBuilder();
        if (input.IsPartial) sb.Append($"PARTIAL REPORT — investigation ended as {inv.Status}{(inv.TerminationReason is null ? "" : $" ({inv.TerminationReason})")}. ");
        if (leading is null)
            sb.Append("No root cause could be confirmed from the collected evidence. ");
        else
            sb.Append($"Leading supported hypothesis: {leading.Description} (confidence {leading.Confidence}). ");
        if (!string.IsNullOrWhiteSpace(input.ModelSummary)) sb.Append(Redactor.Redact(input.ModelSummary));
        foreach (var issue in input.ValidationIssues.Where(i => i.Kind is ValidationIssueKind.UnsupportedClaim or ValidationIssueKind.UnknownEvidence or ValidationIssueKind.ForeignEvidence).Take(3))
            sb.Append($" [Review: {issue.Message}]");
        return sb.ToString().Trim();
    }

    private static string BuildConfidence(ReportHypothesis? leading, IReadOnlyList<ReportHypothesis> all, ReportInput input)
    {
        var sb = new StringBuilder();
        if (leading is not null) sb.Append($"{leading.Id} is supported with {leading.Confidence} confidence: {leading.ConfidenceRationale} ");
        else sb.Append("No hypothesis reached Supported status. ");
        var alt = all.Count(h => h.Status is not (HypothesisStatus.Refuted) && h != leading);
        if (alt > 0) sb.Append($"{alt} alternative hypothesis(es) remain open. ");
        if (input.Correlation.Conflicts.Count > 0) sb.Append($"{input.Correlation.Conflicts.Count} conflicting observation(s) were found. ");
        if (input.ValidationIssues.Count > 0) sb.Append($"{input.ValidationIssues.Count} evidence-validation issue(s) were flagged for review.");
        return sb.ToString().Trim();
    }

    private static string RenderMarkdown(IncidentReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Incident Report — investigation {r.InvestigationId}");
        sb.AppendLine($"_Outcome: **{r.Outcome}**{(r.IsPartial ? " (partial)" : "")} · generated {r.GeneratedAt:u}_\n");
        sb.AppendLine("## Executive Summary").AppendLine(r.ExecutiveSummary).AppendLine();
        sb.AppendLine("## Affected Services");
        foreach (var s in r.AffectedServices) sb.AppendLine($"- {s}");
        sb.AppendLine("\n## Business Impact").AppendLine(r.BusinessImpact).AppendLine();
        sb.AppendLine("## Investigation Scope").AppendLine(r.InvestigationScope).AppendLine();
        sb.AppendLine("## Incident Timeline");
        foreach (var t in r.Timeline) sb.AppendLine($"- `{t.At:HH:mm:ss}Z` {t.Description}{(t.EvidenceIds.Count > 0 ? $" [{string.Join(", ", t.EvidenceIds)}]" : "")}");
        sb.AppendLine("\n## Observed Symptoms");
        foreach (var s in r.ObservedSymptoms) sb.AppendLine($"- {s}");
        sb.AppendLine("\n## Supporting Evidence");
        foreach (var e in r.SupportingEvidence) sb.AppendLine($"- **{e.Id}** ({e.Type}, {e.Source}, {e.Service}, {e.ObservedAt:u}): {e.Description}");
        sb.AppendLine("\n## Root Cause Hypotheses");
        foreach (var h in r.RootCauseHypotheses)
        {
            sb.AppendLine($"### {h.Id} — {h.Status} · {h.Confidence} confidence").AppendLine(h.Description);
            sb.AppendLine($"- Supporting: {(h.SupportingEvidenceIds.Count == 0 ? "none" : string.Join(", ", h.SupportingEvidenceIds))}");
            sb.AppendLine($"- Contradicting: {(h.ContradictingEvidenceIds.Count == 0 ? "none" : string.Join(", ", h.ContradictingEvidenceIds))}");
            if (h.MissingEvidence.Count > 0) sb.AppendLine($"- Missing evidence: {string.Join("; ", h.MissingEvidence)}");
            sb.AppendLine($"- Rationale: {h.ConfidenceRationale}\n");
        }
        if (r.RootCauseHypotheses.Count == 0) sb.AppendLine("_No hypotheses were recorded._\n");
        sb.AppendLine("## Confidence Assessment").AppendLine(r.ConfidenceAssessment).AppendLine();
        sb.AppendLine("## Recommended Actions");
        foreach (var a in r.RecommendedActions) sb.AppendLine($"- [{a.Kind}] {a.Action}{(a.EvidenceIds.Count > 0 ? $" ({string.Join(", ", a.EvidenceIds)})" : "")}");
        sb.AppendLine("\n## Missing Evidence");
        if (r.MissingEvidence.Count == 0) sb.AppendLine("- None identified.");
        foreach (var m in r.MissingEvidence) sb.AppendLine($"- {m}");
        var st = r.Statistics;
        sb.AppendLine("\n## Investigation Statistics");
        sb.AppendLine($"- Iterations: {st.Iterations}; model requests: {st.ModelRequests}; tool calls: {st.ToolCalls} ({st.RejectedToolCalls} rejected)");
        sb.AppendLine($"- Tokens: {st.TotalTokens} (in {st.InputTokens} / out {st.OutputTokens}); estimated cost: ${st.EstimatedCostUsd:0.####}");
        sb.AppendLine($"- Duration: {st.Duration.TotalSeconds:0.#}s");
        return sb.ToString();
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}

internal sealed class EvidenceIdConverter : JsonConverter<IncidentInvestigator.Domain.EvidenceId>
{
    public override IncidentInvestigator.Domain.EvidenceId Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => new(r.GetString() ?? "");
    public override void Write(Utf8JsonWriter w, IncidentInvestigator.Domain.EvidenceId v, JsonSerializerOptions o) => w.WriteStringValue(v.Value);
}

internal sealed class InvestigationIdConverter : JsonConverter<IncidentInvestigator.Domain.InvestigationId>
{
    public override IncidentInvestigator.Domain.InvestigationId Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => new(Guid.Parse(r.GetString()!));
    public override void Write(Utf8JsonWriter w, IncidentInvestigator.Domain.InvestigationId v, JsonSerializerOptions o) => w.WriteStringValue(v.Value);
}
