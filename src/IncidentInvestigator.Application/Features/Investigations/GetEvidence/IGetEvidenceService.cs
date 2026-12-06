namespace IncidentInvestigator.Application.Features.Investigations.GetEvidence;

public interface IGetEvidenceService
{
    /// <exception cref="Features.Investigations.Exceptions.InvestigationNotFoundException"/>
    Task<GetEvidenceResult> GetEvidenceAsync(GetEvidenceQuery query, CancellationToken cancellationToken = default);
}
