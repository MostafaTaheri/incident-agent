using IncidentInvestigator.Domain.Incidents.Enums;

namespace IncidentInvestigator.Domain.Incidents.ValueObjects;

/// <summary>The reported problem that triggered an investigation. A record: immutable with value equality.</summary>
public sealed record Incident(
    string Title,
    string Description,
    IncidentSeverity Severity,
    string ServiceName,
    string Environment,
    DateTimeOffset DetectedAt);
