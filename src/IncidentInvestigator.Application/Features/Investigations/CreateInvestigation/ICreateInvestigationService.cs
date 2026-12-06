namespace IncidentInvestigator.Application.Features.Investigations.CreateInvestigation;

public interface ICreateInvestigationService
{
    Task<CreateInvestigationResult> CreateInvestigationAsync(CreateInvestigationCommand command, CancellationToken cancellationToken = default);
}
