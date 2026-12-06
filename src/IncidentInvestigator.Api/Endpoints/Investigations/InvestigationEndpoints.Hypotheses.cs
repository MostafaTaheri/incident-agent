using IncidentInvestigator.Api.Configurations;
using IncidentInvestigator.Api.Models.Responses.Abstractions;
using IncidentInvestigator.Api.Models.Responses.Investigations;
using IncidentInvestigator.Application.Features.Investigations.GetHypotheses;
using MapsterMapper;

namespace IncidentInvestigator.Api.Endpoints.Investigations;

public static partial class InvestigationEndpoints
{
    private static void MapHypotheses(RouteGroupBuilder group) =>
        group.MapGet("/{id:guid}/hypotheses", GetHypothesesAsync)
            .WithName("GetInvestigationHypotheses")
            .RequireAuthorization(Policies.Read)
            .Produces<GetHypothesesResponse>(StatusCodes.Status200OK)
            .Produces<GeneralResponse>(StatusCodes.Status401Unauthorized)
            .Produces<GeneralResponse>(StatusCodes.Status404NotFound);

    private static async Task<IResult> GetHypothesesAsync(Guid id, IGetHypothesesService service, IMapper mapper, CancellationToken ct)
    {
        var result = await service.GetHypothesesAsync(new GetHypothesesQuery(id), ct);
        return Results.Ok(new GetHypothesesResponse(mapper.Map<GetHypothesesDetailResponse>(result)));
    }
}
