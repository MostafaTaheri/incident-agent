using IncidentInvestigator.Domain;
namespace IncidentInvestigator.Application.Features.Investigations.GetHypotheses;

public sealed record GetHypothesesQuery(Guid InvestigationId);