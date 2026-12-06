namespace IncidentInvestigator.Application.Features.Investigations.GetHypotheses;

public sealed record HypothesisItem(string Id, string Description, string ConfidenceLevel, string Status,
    IReadOnlyList<string> SupportingEvidenceIds, IReadOnlyList<string> ContradictingEvidenceIds, IReadOnlyList<string> MissingEvidence);

public sealed record GetHypothesesResult(IReadOnlyList<HypothesisItem> Items);
