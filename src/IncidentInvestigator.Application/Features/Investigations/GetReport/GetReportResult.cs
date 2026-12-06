using IncidentInvestigator.Domain.Reports;

namespace IncidentInvestigator.Application.Features.Investigations.GetReport;

public sealed record GetReportResult(IncidentReport Report, string Markdown);
