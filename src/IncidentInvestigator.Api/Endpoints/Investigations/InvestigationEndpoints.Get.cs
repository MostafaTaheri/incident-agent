using IncidentInvestigator.Api.Configurations;
using IncidentInvestigator.Api.Models.Responses.Abstractions;
using IncidentInvestigator.Api.Models.Responses.Investigations;
using IncidentInvestigator.Application.Features.Investigations.GetInvestigation;
using MapsterMapper;

namespace IncidentInvestigator.Api.Endpoints.Investigations;

public static partial class InvestigationEndpoints
{
    private static void MapGet(RouteGroupBuilder group) =>
        group.MapGet("/{id:guid}", GetInvestigationAsync)
            .WithName("GetInvestigation")
            .RequireAuthorization(Policies.Read)
            .Produces<GetInvestigationResponse>(StatusCodes.Status200OK)
            .Produces<GeneralResponse>(StatusCodes.Status401Unauthorized)
            .Produces<GeneralResponse>(StatusCodes.Status404NotFound);

    private static async Task<IResult> GetInvestigationAsync(Guid id, IGetInvestigationService service, IMapper mapper, CancellationToken ct)
    {
        var result = await service.GetInvestigationAsync(new GetInvestigationQuery(id), ct);
        return Results.Ok(new GetInvestigationResponse(mapper.Map<InvestigationDetailResponse>(result)));
    }
}
