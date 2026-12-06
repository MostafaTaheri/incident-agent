using IncidentInvestigator.Api.Configurations;
using IncidentInvestigator.Api.Models.Requests.Investigations;
using IncidentInvestigator.Api.Models.Responses.Abstractions;
using IncidentInvestigator.Api.Models.Responses.Investigations;
using IncidentInvestigator.Application.Features.Investigations.CreateInvestigation;
using IncidentInvestigator.Application.Features.Investigations.GetInvestigation;
using MapsterMapper;
using Microsoft.AspNetCore.Mvc;

namespace IncidentInvestigator.Api.Endpoints.Investigations;

public static partial class InvestigationEndpoints
{
    private static void MapCreate(RouteGroupBuilder group) =>
        group.MapPost("/", CreateInvestigationAsync)
            .WithName("CreateInvestigation")
            .RequireAuthorization(Policies.Write)
            .Produces<CreateInvestigationResponse>(StatusCodes.Status202Accepted)
            .Produces<GetInvestigationResponse>(StatusCodes.Status200OK)
            .Produces<GeneralResponse>(StatusCodes.Status400BadRequest)
            .Produces<GeneralResponse>(StatusCodes.Status401Unauthorized)
            .Produces<GeneralResponse>(StatusCodes.Status403Forbidden);

    private static async Task<IResult> CreateInvestigationAsync(CreateInvestigationRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, ICreateInvestigationService service, IMapper mapper, CancellationToken ct)
    {
        if (idempotencyKey is { Length: > 200 })
            return Results.BadRequest(GeneralResponse.Fail("ValidationError", "Idempotency-Key must be at most 200 characters."));

        var result = await service.CreateInvestigationAsync(new CreateInvestigationCommand(request.Title ?? "", request.Description ?? "", request.Severity,
            request.ServiceName ?? "", request.Environment ?? "", request.IncidentStart, request.From, request.To, request.RelatedServices, idempotencyKey), ct);
        var detail = mapper.Map<InvestigationDetailResponse>(result.Investigation);
        return result.Created
            ? Results.Accepted(detail.Links["self"], new CreateInvestigationResponse(detail))
            : Results.Ok(new CreateInvestigationResponse(detail)); // idempotent replay returns the existing investigation
    }
}
