using IncidentInvestigator.Domain.Hypotheses.Enums;
using IncidentInvestigator.Domain.Investigations.Enums;
using IncidentInvestigator.Domain.Investigations.ValueObjects;

namespace IncidentInvestigator.Domain.Reports;

public sealed record ReportTimelineEntry(DateTimeOffset At, string Description, IReadOnlyList<string> EvidenceIds);

public sealed record ReportHypothesis(
    string Id, string Description, ConfidenceLevel Confidence, HypothesisStatus Status,
    IReadOnlyList<string> SupportingEvidenceIds, IReadOnlyList<string> ContradictingEvidenceIds,
    IReadOnlyList<string> MissingEvidence, string ConfidenceRationale);

public sealed record ReportEvidenceItem(string Id, string Source, string Type, string Service, DateTimeOffset ObservedAt, string Description);

public sealed record ReportRecommendation(string Action, string Kind, IReadOnlyList<string> EvidenceIds);

/// <summary>Structured incident report with the 12 sections the design requires.</summary>
public sealed record IncidentReport
{
    public required InvestigationId InvestigationId { get; init; }
    public required bool IsPartial { get; init; }
    public required InvestigationStatus Outcome { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }
    public required string ExecutiveSummary { get; init; }
    public required IReadOnlyList<string> AffectedServices { get; init; }
    public required string BusinessImpact { get; init; }
    public required string InvestigationScope { get; init; }
    public required IReadOnlyList<ReportTimelineEntry> Timeline { get; init; }
    public required IReadOnlyList<string> ObservedSymptoms { get; init; }
    public required IReadOnlyList<ReportEvidenceItem> SupportingEvidence { get; init; }
    public required IReadOnlyList<ReportHypothesis> RootCauseHypotheses { get; init; }
    public required string ConfidenceAssessment { get; init; }
    public required IReadOnlyList<ReportRecommendation> RecommendedActions { get; init; }
    public required IReadOnlyList<string> MissingEvidence { get; init; }
    public required InvestigationStatistics Statistics { get; init; }
}
