namespace IncidentInvestigator.Domain.Reports;

public interface IReportRepository
{
    /// <summary>Inserts the report, or replaces the existing one for the same investigation.</summary>
    Task SaveAsync(IncidentReport report, string markdown, CancellationToken cancellationToken = default);
    Task<StoredReport?> GetAsync(InvestigationId id, CancellationToken cancellationToken = default);
}
