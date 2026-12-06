using IncidentInvestigator.Api.Models.Responses.Abstractions;

namespace IncidentInvestigator.Api.Models.Responses.Investigations;

public sealed record HypothesisDetailResponse(string Id, string Description, string ConfidenceLevel, string Status,
    IReadOnlyList<string> SupportingEvidenceIds, IReadOnlyList<string> ContradictingEvidenceIds, IReadOnlyList<string> MissingEvidence);

public sealed record GetHypothesesDetailResponse(IReadOnlyList<HypothesisDetailResponse> Items);

public sealed class GetHypothesesResponse(GetHypothesesDetailResponse data) : BaseResponse<GetHypothesesDetailResponse>(data);
