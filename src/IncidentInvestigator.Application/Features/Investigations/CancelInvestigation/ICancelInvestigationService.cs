namespace IncidentInvestigator.Application.Features.Investigations.CancelInvestigation;

public interface ICancelInvestigationService
{
    /// <exception cref="Features.Investigations.Exceptions.InvestigationNotFoundException"/>
    /// <exception cref="Features.Investigations.Exceptions.InvestigationAlreadyFinishedException">Already finished.</exception>
    Task CancelInvestigationAsync(CancelInvestigationCommand command, CancellationToken cancellationToken = default);
}
