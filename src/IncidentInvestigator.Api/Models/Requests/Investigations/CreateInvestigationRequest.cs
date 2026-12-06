using IncidentInvestigator.Domain.Incidents.Enums;

namespace IncidentInvestigator.Api.Models.Requests.Investigations;

public sealed record CreateInvestigationRequest
{
    public string? Title { get; init; }
    public string? Description { get; init; }
    public IncidentSeverity Severity { get; init; } = IncidentSeverity.Medium;
    public string? ServiceName { get; init; }
    public string? Environment { get; init; }
    public DateTimeOffset? IncidentStart { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public string[]? RelatedServices { get; init; }
}
