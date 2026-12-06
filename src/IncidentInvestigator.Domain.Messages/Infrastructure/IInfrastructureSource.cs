namespace IncidentInvestigator.Domain.Messages;

public sealed record InfraObservation(DateTimeOffset At, string Service, string Summary, string? CorrelationId = null);
/// <summary>Kinds: k8s.pods, k8s.restarts, k8s.deployment, k8s.events, k8s.resources, db.waits, db.blocking, db.connections,
/// redis.health, redis.latency, queue.backlog, queue.consumers, dependencies.</summary>
public sealed record InfraQuery(string Kind, string Service, DateTimeOffset From, DateTimeOffset To);

public interface IInfrastructureSource
{
    bool Supports(string kind);
    Task<IReadOnlyList<InfraObservation>> QueryAsync(InfraQuery query, CancellationToken ct);
}
