using IncidentInvestigator.Domain.Incidents.Enums;
using IncidentInvestigator.Domain.Incidents;

namespace IncidentInvestigator.Application.Features.Investigations.CreateInvestigation;

public sealed record CreateInvestigationCommand(
    string Title, string Description, IncidentSeverity Severity, string ServiceName, string Environment,
    DateTimeOffset? IncidentStart, DateTimeOffset? From, DateTimeOffset? To,
    IReadOnlyCollection<string>? RelatedServices, string? IdempotencyKey);
