using IncidentInvestigator.Domain.Abstractions;

namespace IncidentInvestigator.Domain.Reports;

/// <summary>A generated report plus its markdown rendering; one per investigation (keyed by InvestigationId).</summary>
public sealed class StoredReport : Entity<InvestigationId>, IAggregateRoot
{
    // For EF Core.
    private StoredReport() { Report = null!; Markdown = null!; }

    public StoredReport(IncidentReport report, string markdown)
    {
        Id = report.InvestigationId;
        Report = report;
        Markdown = markdown;
    }

    public IncidentReport Report { get; private set; }
    public string Markdown { get; private set; }

    public void Replace(IncidentReport report, string markdown) { Report = report; Markdown = markdown; }
}
