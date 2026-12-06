using IncidentInvestigator.Domain.Evidence.Enums;
using IncidentInvestigator.Domain.Hypotheses.Enums;
using IncidentInvestigator.Domain.Incidents.Enums;
using IncidentInvestigator.Domain.Incidents.ValueObjects;
using IncidentInvestigator.Domain.Investigations.Enums;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using System.Text.Json;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Incidents;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Harness.Reasoning;
using DomainEvidence = IncidentInvestigator.Domain.Evidence.Evidence;

namespace IncidentInvestigator.UnitTests;

public class ReasoningTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly InvestigationId Inv = InvestigationId.New();
    private static readonly InvestigationScope Scope = new("checkout", "production", T0, T0.AddHours(2));
    private static int _n;

    private static DomainEvidence Ev(EvidenceType type, string source, string text, double minutes, string service = "checkout", string? corr = null) =>
        new(new EvidenceId($"EV-{++_n:x8}"), Inv, source, type, service, T0.AddMinutes(minutes), T0.AddHours(3), text, "ref", corr);

    // ---- Validator ----
    [Fact]
    public void Validator_RejectsFabricatedAndForeignReferences()
    {
        var real = Ev(EvidenceType.Log, "Logs", "err", 5);
        var foreign = new DomainEvidence(new EvidenceId("EV-ffffffff"), InvestigationId.New(), "Logs", EvidenceType.Log, "x", T0, T0, "other", "r");
        var v = new EvidenceValidator();
        var r = v.ValidateReferences(Inv, [real.Id.Value, "EV-00000000", "EV-ffffffff"], [real, foreign]);
        Assert.Contains(r.Issues, i => i.Kind == ValidationIssueKind.UnknownEvidence && i.Reference == "EV-00000000");
        Assert.Contains(r.Issues, i => i.Kind == ValidationIssueKind.ForeignEvidence && i.Reference == "EV-ffffffff");
        Assert.DoesNotContain(r.Issues, i => i.Reference == real.Id.Value);
    }

    [Fact]
    public void Validator_FlagsSupportedHypothesisWithoutValidEvidence_AndUnsupportedHighConfidence()
    {
        var v = new EvidenceValidator();
        var h = new Hypothesis(new HypothesisId("H1"), Inv, "x");
        h.AddSupporting(new EvidenceId("EV-12345678"));
        h.SetStatus(HypothesisStatus.Supported);
        h.SetConfidence(ConfidenceLevel.High);
        var r = v.ValidateHypothesis(h, []);
        Assert.Contains(r.Issues, i => i.Kind == ValidationIssueKind.UnsupportedConclusion);
        Assert.Contains(r.Issues, i => i.Kind == ValidationIssueKind.UnknownEvidence);
    }

    [Fact]
    public void Validator_FlagsUncitedClaims_AndInterpretationsPresentedAsFact()
    {
        var e = Ev(EvidenceType.Log, "Logs", "err", 5);
        var v = new EvidenceValidator();
        Assert.Contains(v.ValidateClaim(Inv, "The root cause is the cache.", [], [e]).Issues, i => i.Kind == ValidationIssueKind.UnsupportedClaim);
        Assert.Contains(v.ValidateClaim(Inv, $"The outage was caused by the deploy {e.Id}.", [], [e]).Issues, i => i.Kind == ValidationIssueKind.Interpretation);
        Assert.True(v.ValidateClaim(Inv, $"The outage was likely caused by the deploy {e.Id}.", [], [e]).IsValid);
        Assert.True(v.ValidateClaim(Inv, "Error rate rose.", [e.Id.Value], [e]).IsValid);
    }

    // ---- Correlator ----
    [Fact]
    public void Correlator_FindsDeploymentOnset_WithoutClaimingCausation()
    {
        var deploy = Ev(EvidenceType.Deployment, "Deployments", "Deployment 2.31", 55);
        var metric = Ev(EvidenceType.Metric, "Metrics", "Error rate elevated vs baseline", 60);
        var r = new EvidenceCorrelator().Correlate(Scope, T0.AddMinutes(60), [deploy, metric]);
        var c = Assert.Single(r.Correlations, c => c.Kind == CorrelationKind.DeploymentOnset);
        Assert.False(c.ImpliesCausation);
        Assert.Contains("temporal", c.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(r.Correlations, c => c.Kind == CorrelationKind.TemporalProximity && c.Description.Contains("causation"));
    }

    [Fact]
    public void Correlator_LinksExceptionsToMetricAnomalies_AndSharedCorrelationIds()
    {
        var ex = Ev(EvidenceType.Exception, "Sentry", "NullReferenceException", 58, corr: "t-1");
        var log = Ev(EvidenceType.Log, "Logs", "500 returned", 58, corr: "t-1");
        var metric = Ev(EvidenceType.Metric, "Metrics", "Error rate spike above baseline", 59);
        var r = new EvidenceCorrelator().Correlate(Scope, T0.AddMinutes(60), [ex, log, metric]);
        Assert.Contains(r.Correlations, c => c.Kind == CorrelationKind.ExceptionMetricAnomaly);
        Assert.Contains(r.Correlations, c => c.Kind == CorrelationKind.SharedCorrelationId);
        Assert.Contains(r.Correlations, c => c.Kind == CorrelationKind.BaselineDeviation);
    }

    [Fact]
    public void Correlator_FlagsDependencyFailures_Conflicts_AndMissingTelemetry()
    {
        var dep = Ev(EvidenceType.DependencyObservation, "Redis", "Redis connection timeout", 58);
        var healthy = Ev(EvidenceType.Metric, "Health", "Service healthy, within normal range", 58);
        var bad = Ev(EvidenceType.Metric, "Metrics", "Error rate 12% errors", 59);
        var r = new EvidenceCorrelator().Correlate(Scope, T0.AddMinutes(60), [dep, healthy, bad], ["SearchLogs"]);
        Assert.Contains(r.Correlations, c => c.Kind == CorrelationKind.DependencyFailure);
        Assert.NotEmpty(r.Conflicts);
        Assert.Contains(r.MissingTelemetry, m => m.Contains("log", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(r.MissingTelemetry, m => m.Contains("SearchLogs"));
    }

    [Fact]
    public void Correlator_ReportsMissingTelemetry_WhenNothingNearOnset()
    {
        var r = new EvidenceCorrelator().Correlate(Scope, T0.AddMinutes(60), [Ev(EvidenceType.Log, "Logs", "old", 5)]);
        Assert.Contains(r.MissingTelemetry, m => m.Contains("onset"));
    }

    // ---- Confidence ----
    private static CorrelationResult NoCorrelation => new([], [], []);

    private static Hypothesis Hyp(string id, params DomainEvidence[] support)
    {
        var h = new Hypothesis(new HypothesisId(id), Inv, "d " + id);
        foreach (var e in support) h.AddSupporting(e.Id);
        return h;
    }

    [Fact]
    public void Confidence_NoSupport_IsLow()
    {
        var h = Hyp("H1");
        Assert.Equal(ConfidenceLevel.Low, new HypothesisConfidenceEvaluator().Evaluate(h, [h], [], NoCorrelation, T0.AddHours(1)).Level);
    }

    [Fact]
    public void Confidence_IndependentCorroboration_ReachesHigh_WhenUncontested()
    {
        var a = Ev(EvidenceType.Exception, "Sentry", "NRE", 58); var b = Ev(EvidenceType.Log, "Logs", "NRE log", 58); var c = Ev(EvidenceType.Metric, "Metrics", "errors up", 59);
        var h = Hyp("H1", a, b, c);
        var other = Hyp("H2");
        var res = new HypothesisConfidenceEvaluator().Evaluate(h, [h, other], [a, b, c], NoCorrelation, T0.AddHours(1));
        Assert.Equal(ConfidenceLevel.High, res.Level);
    }

    [Fact]
    public void Confidence_SingleSource_IsAtMostLow()
    {
        var a = Ev(EvidenceType.Log, "Logs", "one", 58); var b = Ev(EvidenceType.Log, "Logs", "two", 59);
        var h = Hyp("H1", a, b);
        Assert.Equal(ConfidenceLevel.Low, new HypothesisConfidenceEvaluator().Evaluate(h, [h], [a, b], NoCorrelation, T0.AddHours(1)).Level);
    }

    [Fact]
    public void Confidence_IsReducedByContradictions_Competitors_MissingEvidence_AndMissingTelemetry()
    {
        var a = Ev(EvidenceType.Exception, "Sentry", "NRE", 58); var b = Ev(EvidenceType.Log, "Logs", "NRE log", 58); var c = Ev(EvidenceType.Metric, "Metrics", "errors up", 59);
        var ev = new[] { a, b, c };
        var eval = new HypothesisConfidenceEvaluator();

        var contradicted = Hyp("H1", a, b, c); contradicted.AddContradicting(c.Id);
        Assert.True(eval.Evaluate(contradicted, [contradicted], ev, NoCorrelation, T0.AddHours(1)).Level <= ConfidenceLevel.Medium);

        var h = Hyp("H1", a, b, c); var rival = Hyp("H2", a, b, c);
        Assert.True(eval.Evaluate(h, [h, rival], ev, NoCorrelation, T0.AddHours(1)).Level <= ConfidenceLevel.Medium);

        var unverified = Hyp("H1", a, b, c); unverified.AddMissingEvidence("heap dump");
        Assert.True(eval.Evaluate(unverified, [unverified], ev, NoCorrelation, T0.AddHours(1)).Level <= ConfidenceLevel.Medium);

        var clean = Hyp("H1", a, b, c);
        var gaps = new CorrelationResult([], [], ["No logs"], ["No logs"]);
        var nonCritical = new CorrelationResult([], [], ["Tool X returned no data"]);
        Assert.Equal(ConfidenceLevel.High, eval.Evaluate(clean, [clean], ev, nonCritical, T0.AddHours(1)).Level);
        Assert.True(eval.Evaluate(clean, [clean], ev, gaps, T0.AddHours(1)).Level < ConfidenceLevel.High);
    }

    [Fact]
    public void Confidence_DeploymentOnlyEvidence_IsLow()
    {
        var d1 = Ev(EvidenceType.Deployment, "Deployments", "deploy", 55); var d2 = Ev(EvidenceType.Deployment, "Git", "deploy2", 56);
        var h = Hyp("H1", d1, d2);
        var res = new HypothesisConfidenceEvaluator().Evaluate(h, [h], [d1, d2], NoCorrelation, T0.AddHours(1));
        Assert.Equal(ConfidenceLevel.Low, res.Level);
        Assert.Contains("causation", res.Rationale);
    }

    // ---- Report ----
    [Fact]
    public void Report_HasAllTwelveSections_InMarkdownAndJson_AndMarksUnknownImpact()
    {
        var inv = Investigation.Create(Inv, new Incident("Checkout down", "500s", IncidentSeverity.High, "checkout", "production", T0.AddMinutes(60)), Scope, T0);
        inv.TransitionTo(InvestigationStatus.CollectingEvidence, T0);
        inv.TransitionTo(InvestigationStatus.GeneratingReport, T0);
        inv.TransitionTo(InvestigationStatus.Completed, T0);
        var a = Ev(EvidenceType.Exception, "Sentry", "NRE in TaxClient", 58); var b = Ev(EvidenceType.Log, "Logs", "500", 58);
        var h = Hyp("H1", a, b); h.SetStatus(HypothesisStatus.Supported); h.AddMissingEvidence("stack trace diff");
        var gen = new IncidentReportGenerator();
        var generated = gen.Generate(new ReportInput(inv, [a, b], [h], NoCorrelation, new Dictionary<HypothesisId, ConfidenceAssessment> { [h.Id] = new(ConfidenceLevel.Medium, "because") },
            "Likely the deploy.", [new ReportRecommendationInput("Roll back", "remediation", [a.Id.Value])], [], false), T0);

        foreach (var heading in new[] { "Executive Summary", "Affected Services", "Business Impact", "Investigation Scope", "Incident Timeline", "Observed Symptoms",
                     "Supporting Evidence", "Root Cause Hypotheses", "Confidence Assessment", "Recommended Actions", "Missing Evidence", "Investigation Statistics" })
            Assert.Contains($"## {heading}", generated.Markdown);
        Assert.Contains("Unknown", generated.Report.BusinessImpact);
        Assert.Contains(generated.Report.RecommendedActions, r => r.Kind == "verification" && r.Action.Contains("stack trace diff"));
        Assert.Contains(a.Id.Value, generated.Markdown);

        using var doc = JsonDocument.Parse(generated.Json);
        Assert.Equal("Completed", doc.RootElement.GetProperty("outcome").GetString());
        Assert.Equal("Supported", doc.RootElement.GetProperty("rootCauseHypotheses")[0].GetProperty("status").GetString());
        Assert.False(doc.RootElement.GetProperty("isPartial").GetBoolean());
    }

    [Fact]
    public void Report_DropsReferencesToNonexistentEvidence_AndRedactsSecrets()
    {
        var inv = Investigation.Create(Inv, new Incident("t", "token=abcdef123456 leaked", IncidentSeverity.Low, "checkout", "production", T0), Scope, T0);
        var h = new Hypothesis(new HypothesisId("H1"), Inv, "d"); h.AddSupporting(new EvidenceId("EV-99999999"));
        var generated = new IncidentReportGenerator().Generate(new ReportInput(inv, [], [h], NoCorrelation, new Dictionary<HypothesisId, ConfidenceAssessment>(),
            "Contact ops@example.com", [new ReportRecommendationInput("do", "verification", ["EV-99999999"])], [], true), T0);
        Assert.Empty(generated.Report.RootCauseHypotheses[0].SupportingEvidenceIds);
        Assert.Empty(generated.Report.RecommendedActions.First().EvidenceIds);
        Assert.DoesNotContain("ops@example.com", generated.Markdown);
        Assert.DoesNotContain("abcdef123456", generated.Markdown);
        Assert.Contains("PARTIAL", generated.Report.ExecutiveSummary);
    }
}
