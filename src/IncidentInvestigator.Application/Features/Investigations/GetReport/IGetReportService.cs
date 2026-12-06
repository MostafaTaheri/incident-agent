namespace IncidentInvestigator.Application.Features.Investigations.GetReport;

public interface IGetReportService
{
    /// <exception cref="Features.Investigations.Exceptions.InvestigationNotFoundException"/>
    /// <exception cref="Features.Investigations.Exceptions.InvestigationNotFinishedException">The investigation has not finished yet.</exception>
    /// <exception cref="Features.Investigations.Exceptions.ReportNotFoundException">It finished without producing a report.</exception>
    Task<GetReportResult> GetReportAsync(GetReportQuery query, CancellationToken cancellationToken = default);
}
