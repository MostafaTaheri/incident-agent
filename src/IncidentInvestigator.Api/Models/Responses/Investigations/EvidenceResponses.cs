using IncidentInvestigator.Api.Models.Responses.Abstractions;

namespace IncidentInvestigator.Api.Models.Responses.Investigations;

public sealed record EvidenceDetailResponse(string Id, string Source, string Type, string ServiceName, DateTimeOffset ObservedAt, DateTimeOffset CollectedAt,
    string Description, string SourceReference, string? CorrelationId);

public sealed record GetEvidenceDetailResponse(IReadOnlyList<EvidenceDetailResponse> Items);

public sealed class GetEvidenceResponse(GetEvidenceDetailResponse data) : BaseResponse<GetEvidenceDetailResponse>(data);
