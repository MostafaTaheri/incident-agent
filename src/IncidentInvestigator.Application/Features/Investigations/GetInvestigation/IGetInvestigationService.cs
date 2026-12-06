namespace IncidentInvestigator.Application.Features.Investigations.GetInvestigation;

public interface IGetInvestigationService
{
    /// <exception cref="Features.Investigations.Exceptions.InvestigationNotFoundException"/>
    Task<InvestigationResult> GetInvestigationAsync(GetInvestigationQuery query, CancellationToken cancellationToken = default);
}
