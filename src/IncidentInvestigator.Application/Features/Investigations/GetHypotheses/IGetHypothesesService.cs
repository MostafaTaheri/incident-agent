namespace IncidentInvestigator.Application.Features.Investigations.GetHypotheses;

public interface IGetHypothesesService
{
    /// <exception cref="Features.Investigations.Exceptions.InvestigationNotFoundException"/>
    Task<GetHypothesesResult> GetHypothesesAsync(GetHypothesesQuery query, CancellationToken cancellationToken = default);
}
