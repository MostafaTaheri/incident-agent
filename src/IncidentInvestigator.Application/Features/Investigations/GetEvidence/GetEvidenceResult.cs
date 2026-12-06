namespace IncidentInvestigator.Application.Features.Investigations.GetEvidence;

public sealed record EvidenceItem(string Id, string Source, string Type, string ServiceName, DateTimeOffset ObservedAt, DateTimeOffset CollectedAt,
    string Description, string SourceReference, string? CorrelationId);

public sealed record GetEvidenceResult(IReadOnlyList<EvidenceItem> Items);
