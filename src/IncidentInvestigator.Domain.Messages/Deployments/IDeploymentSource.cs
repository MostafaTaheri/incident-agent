namespace IncidentInvestigator.Domain.Messages;

public sealed record DeploymentRecord(DateTimeOffset At, string Service, string Version, string? PreviousVersion, string? Change, string? DeployedBy);

public interface IDeploymentSource
{
    Task<IReadOnlyList<DeploymentRecord>> ListAsync(string service, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}
