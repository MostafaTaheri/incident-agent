using IncidentInvestigator.Domain.Evidence.Enums;
using IncidentInvestigator.Domain.Hypotheses.Enums;
using IncidentInvestigator.Domain.Incidents.Enums;
using IncidentInvestigator.Domain.Incidents.ValueObjects;
using IncidentInvestigator.Domain.Investigations.Enums;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Incidents;
using IncidentInvestigator.Domain.Investigations;
using DomainEvidence = IncidentInvestigator.Domain.Evidence.Evidence;

namespace IncidentInvestigator.UnitTests;

public class DomainTests
{
    private static Investigation NewInvestigation() =>
        Investigation.Create(InvestigationId.New(), new Incident("t", "d", IncidentSeverity.High, "svc", "production", DateTimeOffset.UtcNow),
            new InvestigationScope("svc", "production", DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow), DateTimeOffset.UtcNow);

    [Fact]
    public void Lifecycle_FollowsHappyPath()
    {
        var i = NewInvestigation();
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(InvestigationStatus.Pending, i.Status);
        i.TransitionTo(InvestigationStatus.CollectingEvidence, now);
        i.TransitionTo(InvestigationStatus.Analyzing, now);
        i.TransitionTo(InvestigationStatus.GeneratingReport, now);
        i.TransitionTo(InvestigationStatus.Completed, now);
        Assert.True(i.IsTerminal);
        Assert.NotNull(i.StartedAt);
        Assert.NotNull(i.CompletedAt);
    }

    [Theory]
    [InlineData(InvestigationStatus.Pending, InvestigationStatus.Completed)]
    [InlineData(InvestigationStatus.Pending, InvestigationStatus.Analyzing)]
    [InlineData(InvestigationStatus.Completed, InvestigationStatus.CollectingEvidence)]
    [InlineData(InvestigationStatus.Cancelled, InvestigationStatus.Completed)]
    public void Lifecycle_RejectsInvalidTransitions(InvestigationStatus from, InvestigationStatus to)
    {
        var i = NewInvestigation();
        // Drive to `from`
        var now = DateTimeOffset.UtcNow;
        switch (from)
        {
            case InvestigationStatus.Completed:
                i.TransitionTo(InvestigationStatus.CollectingEvidence, now); i.TransitionTo(InvestigationStatus.GeneratingReport, now); i.TransitionTo(InvestigationStatus.Completed, now); break;
            case InvestigationStatus.Cancelled:
                i.TransitionTo(InvestigationStatus.Cancelled, now); break;
        }
        Assert.Throws<InvalidInvestigationTransitionException>(() => i.TransitionTo(to, now));
    }

    [Theory]
    [InlineData(InvestigationStatus.Failed)]
    [InlineData(InvestigationStatus.Cancelled)]
    [InlineData(InvestigationStatus.BudgetExceeded)]
    [InlineData(InvestigationStatus.Inconclusive)]
    public void Lifecycle_SupportsTerminalStatesFromRunning(InvestigationStatus terminal)
    {
        var i = NewInvestigation();
        i.TransitionTo(InvestigationStatus.CollectingEvidence, DateTimeOffset.UtcNow);
        i.TransitionTo(terminal, DateTimeOffset.UtcNow, "why");
        Assert.True(i.IsTerminal);
        Assert.Equal("why", i.TerminationReason);
    }

    [Fact]
    public void Scope_RejectsInvertedRange_AndMatchesServices()
    {
        Assert.Throws<InvestigationArgumentException>(() => new InvestigationScope("s", "p", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(-1)));
        var scope = new InvestigationScope("Checkout", "prod", DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow, ["payments"]);
        Assert.True(scope.IncludesService("checkout"));
        Assert.True(scope.IncludesService("PAYMENTS"));
        Assert.False(scope.IncludesService("search"));
    }

    [Fact]
    public void Hypothesis_CannotBeSupportedWithoutEvidence()
    {
        var h = new Hypothesis(new HypothesisId("H1"), InvestigationId.New(), "d");
        Assert.Throws<HypothesisInvalidOperationException>(() => h.SetStatus(HypothesisStatus.Supported));
        h.AddSupporting(new EvidenceId("EV-1"));
        h.SetStatus(HypothesisStatus.Supported);
        Assert.Equal(HypothesisStatus.Supported, h.Status);
        h.Refute();
        Assert.Equal(HypothesisStatus.Refuted, h.Status);
    }

    [Fact]
    public void Evidence_IsImmutable_AndDedupKeyIgnoresIdsAndCollectionTime()
    {
        var inv = InvestigationId.New();
        var t = DateTimeOffset.UtcNow;
        var a = new DomainEvidence(new EvidenceId("EV-a"), inv, "Logs", EvidenceType.Log, "svc", t, t, "boom", "ref");
        var b = new DomainEvidence(new EvidenceId("EV-b"), inv, "Logs", EvidenceType.Log, "svc", t, t.AddMinutes(5), "boom", "ref");
        var c = new DomainEvidence(new EvidenceId("EV-c"), inv, "Logs", EvidenceType.Log, "svc", t, t, "different", "ref");
        Assert.Equal(a.DeduplicationKey(), b.DeduplicationKey());
        Assert.NotEqual(a.DeduplicationKey(), c.DeduplicationKey());
        Assert.NotEqual(a.CollectedAt, b.CollectedAt);
    }

    [Fact]
    public void Evidence_RequiresDescription() =>
        Assert.Throws<EvidenceArgumentException>(() => new DomainEvidence(new EvidenceId("x"), InvestigationId.New(), "s", EvidenceType.Log, "svc", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, " ", "r"));
}
