using IncidentInvestigator.Domain;
namespace IncidentInvestigator.Application.Features.Investigations.GetReport;

public sealed record GetReportQuery(Guid InvestigationId);