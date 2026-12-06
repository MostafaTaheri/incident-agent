using IncidentInvestigator.Domain.Abstractions;
using IncidentInvestigator.Domain.Incidents.ValueObjects;
using IncidentInvestigator.Domain.Investigations.Enums;
using IncidentInvestigator.Domain.Investigations.ValueObjects;

namespace IncidentInvestigator.Domain.Investigations;

public sealed class Investigation : Entity<InvestigationId>, IAggregateRoot
{
    private static readonly IReadOnlyDictionary<InvestigationStatus, InvestigationStatus[]> Allowed =
        new Dictionary<InvestigationStatus, InvestigationStatus[]>
        {
            [InvestigationStatus.Pending] = [InvestigationStatus.CollectingEvidence, InvestigationStatus.Cancelled, InvestigationStatus.Failed],
            [InvestigationStatus.CollectingEvidence] = [InvestigationStatus.Analyzing, InvestigationStatus.GeneratingReport, InvestigationStatus.Failed, InvestigationStatus.Cancelled, InvestigationStatus.BudgetExceeded, InvestigationStatus.Inconclusive],
            [InvestigationStatus.Analyzing] = [InvestigationStatus.CollectingEvidence, InvestigationStatus.GeneratingReport, InvestigationStatus.Failed, InvestigationStatus.Cancelled, InvestigationStatus.BudgetExceeded, InvestigationStatus.Inconclusive],
            [InvestigationStatus.GeneratingReport] = [InvestigationStatus.Completed, InvestigationStatus.Inconclusive, InvestigationStatus.Failed, InvestigationStatus.Cancelled, InvestigationStatus.BudgetExceeded],
        };

    // For EF Core.
    private Investigation() { Incident = null!; Scope = null!; Statistics = new InvestigationStatistics(); }

    private Investigation(InvestigationId id, Incident incident, InvestigationScope scope, DateTimeOffset createdAt, string? idempotencyKey)
    {
        Id = id;
        Incident = incident;
        Scope = scope;
        CreatedAt = createdAt;
        IdempotencyKey = idempotencyKey;
        Status = InvestigationStatus.Pending;
        Statistics = new InvestigationStatistics();
    }

    public Incident Incident { get; private set; }
    public InvestigationScope Scope { get; private set; }
    public InvestigationStatus Status { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public string? TerminationReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public InvestigationStatistics Statistics { get; private set; }

    public bool IsTerminal => Status.IsTerminal();

    public static Investigation Create(InvestigationId id, Incident incident, InvestigationScope scope, DateTimeOffset createdAt, string? idempotencyKey = null)
    {
        ArgumentNullException.ThrowIfNull(incident);
        ArgumentNullException.ThrowIfNull(scope);
        return new Investigation(id, incident, scope, createdAt, idempotencyKey);
    }

    public bool CanTransitionTo(InvestigationStatus next) =>
        Allowed.TryGetValue(Status, out var targets) && targets.Contains(next);

    public void TransitionTo(InvestigationStatus next, DateTimeOffset now, string? reason = null)
    {
        if (Status == next && !next.IsTerminal()) return;
        if (!CanTransitionTo(next)) throw new InvalidInvestigationTransitionException(Status, next);
        if (Status == InvestigationStatus.Pending) StartedAt = now;
        Status = next;
        if (next.IsTerminal())
        {
            CompletedAt = now;
            TerminationReason = reason is { Length: > 1000 } ? reason[..1000] : reason;
        }
    }

    public void UpdateStatistics(InvestigationStatistics statistics) =>
        Statistics = statistics ?? throw new InvestigationArgumentException("Statistics are required.", nameof(statistics));
}
