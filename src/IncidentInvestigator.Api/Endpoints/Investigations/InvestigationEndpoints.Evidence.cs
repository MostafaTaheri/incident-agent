using IncidentInvestigator.Api.Configurations;
using IncidentInvestigator.Api.Models.Responses.Abstractions;
using IncidentInvestigator.Api.Models.Responses.Investigations;
using IncidentInvestigator.Application.Features.Investigations.GetEvidence;
using MapsterMapper;

namespace IncidentInvestigator.Api.Endpoints.Investigations;

public static partial class InvestigationEndpoints
{
    private static void MapEvidence(RouteGroupBuilder group) =>
        group.MapGet("/{id:guid}/evidence", GetEvidenceAsync)
            .WithName("GetInvestigationEvidence")
            .RequireAuthorization(Policies.Read)
            .Produces<GetEvidenceResponse>(StatusCodes.Status200OK)
            .Produces<GeneralResponse>(StatusCodes.Status401Unauthorized)
            .Produces<GeneralResponse>(StatusCodes.Status404NotFound);

    private static async Task<IResult> GetEvidenceAsync(Guid id, IGetEvidenceService service, IMapper mapper, CancellationToken ct)
    {
        var result = await service.GetEvidenceAsync(new GetEvidenceQuery(id), ct);
        return Results.Ok(new GetEvidenceResponse(mapper.Map<GetEvidenceDetailResponse>(result)));
    }
}
