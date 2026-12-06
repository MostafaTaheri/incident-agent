namespace IncidentInvestigator.Domain.Messages;

public sealed record HealthRecord(DateTimeOffset At, string Service, string Status, string? Detail);

public interface IHealthSource
{
    Task<HealthRecord?> GetAsync(string service, CancellationToken ct);
}
