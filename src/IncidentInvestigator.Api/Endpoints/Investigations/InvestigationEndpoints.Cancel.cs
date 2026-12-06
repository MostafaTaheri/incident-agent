using IncidentInvestigator.Api.Configurations;
using IncidentInvestigator.Api.Models.Responses.Abstractions;
using IncidentInvestigator.Application.Features.Investigations.CancelInvestigation;

namespace IncidentInvestigator.Api.Endpoints.Investigations;

public static partial class InvestigationEndpoints
{
    private static void MapCancel(RouteGroupBuilder group) =>
        group.MapPost("/{id:guid}/cancel", CancelInvestigationAsync)
            .WithName("CancelInvestigation")
            .RequireAuthorization(Policies.Write)
            .Produces<GeneralResponse>(StatusCodes.Status202Accepted)
            .Produces<GeneralResponse>(StatusCodes.Status401Unauthorized)
            .Produces<GeneralResponse>(StatusCodes.Status403Forbidden)
            .Produces<GeneralResponse>(StatusCodes.Status404NotFound)
            .Produces<GeneralResponse>(StatusCodes.Status409Conflict);

    private static async Task<IResult> CancelInvestigationAsync(Guid id, ICancelInvestigationService service, CancellationToken ct)
    {
        await service.CancelInvestigationAsync(new CancelInvestigationCommand(id), ct);
        return Results.Accepted($"{MappingConfig.RouteBase}/{id}", GeneralResponse.Ok());
    }
}
