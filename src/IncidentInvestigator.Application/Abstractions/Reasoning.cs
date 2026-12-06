using IncidentInvestigator.Domain.Hypotheses.Enums;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.Reports;

namespace IncidentInvestigator.Application.Abstractions;

public interface IInvestigationOrchestrator
{
    /// <summary>Runs the investigation to a terminal state. Never throws for investigation-level failures; the outcome is persisted.</summary>
    Task RunAsync(InvestigationId id, CancellationToken cancellationToken);
}

// ---- Correlation (TASK-022) ----
public enum CorrelationKind { SameService, TemporalProximity, SharedCorrelationId, ExceptionMetricAnomaly, DeploymentOnset, DependencyFailure, BaselineDeviation }

public sealed record EvidenceCorrelation(
    CorrelationKind Kind, IReadOnlyList<EvidenceId> EvidenceIds, string Description, bool ImpliesCausation = false);

public sealed record EvidenceConflict(IReadOnlyList<EvidenceId> EvidenceIds, string Description);

public sealed record CorrelationResult(
    IReadOnlyList<EvidenceCorrelation> Correlations,
    IReadOnlyList<EvidenceConflict> Conflicts,
    IReadOnlyList<string> MissingTelemetry,
    /// <summary>Gaps that materially weaken any conclusion (no logs, no metrics, nothing near onset). A subset of <see cref="MissingTelemetry"/>.</summary>
    IReadOnlyList<string>? CriticalGaps = null)
{
    public IReadOnlyList<string> Critical => CriticalGaps ?? [];
}

public interface IEvidenceCorrelator
{
    /// <param name="emptySources">Tools that ran but returned no data; each indicates possibly missing telemetry.</param>
    CorrelationResult Correlate(InvestigationScope scope, DateTimeOffset incidentOnset, IReadOnlyList<Evidence> evidence,
        IReadOnlyCollection<string>? emptySources = null);
}

// ---- Confidence (TASK-023) ----
public sealed record ConfidenceAssessment(ConfidenceLevel Level, string Rationale);

public interface IHypothesisConfidenceEvaluator
{
    ConfidenceAssessment Evaluate(Hypothesis hypothesis, IReadOnlyList<Hypothesis> allHypotheses,
        IReadOnlyList<Evidence> evidence, CorrelationResult correlation, DateTimeOffset now);
}

// ---- Validation (TASK-024) ----
public enum ValidationIssueKind { UnknownEvidence, ForeignEvidence, UnsupportedConclusion, UnsupportedClaim, Interpretation }

public sealed record ValidationIssue(ValidationIssueKind Kind, string Message, string? Reference = null);

public sealed record ValidationResult(IReadOnlyList<ValidationIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}

public interface IEvidenceValidator
{
    /// <summary>Checks a set of evidence references against evidence that exists and belongs to the investigation.</summary>
    ValidationResult ValidateReferences(InvestigationId id, IEnumerable<string> references, IReadOnlyList<Evidence> knownEvidence);
    ValidationResult ValidateHypothesis(Hypothesis hypothesis, IReadOnlyList<Evidence> knownEvidence);
    /// <summary>Flags free-text claims (e.g. a summary) that cite no evidence or cite evidence that does not exist.</summary>
    ValidationResult ValidateClaim(InvestigationId id, string claim, IReadOnlyList<string> citedEvidence, IReadOnlyList<Evidence> knownEvidence);
}

// ---- Reporting (TASK-025) ----
public sealed record ReportRecommendationInput(string Action, string Kind, IReadOnlyList<string> EvidenceIds);

public sealed record ReportInput(
    Investigation Investigation,
    IReadOnlyList<Evidence> Evidence,
    IReadOnlyList<Hypothesis> Hypotheses,
    CorrelationResult Correlation,
    IReadOnlyDictionary<HypothesisId, ConfidenceAssessment> Confidence,
    string? ModelSummary,
    IReadOnlyList<ReportRecommendationInput> Recommendations,
    IReadOnlyList<ValidationIssue> ValidationIssues,
    bool IsPartial);

public sealed record GeneratedReport(IncidentReport Report, string Markdown, string Json);

public interface IIncidentReportGenerator
{
    GeneratedReport Generate(ReportInput input, DateTimeOffset now);
}
