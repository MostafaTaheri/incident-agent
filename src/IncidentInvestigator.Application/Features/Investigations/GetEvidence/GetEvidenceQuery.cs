using IncidentInvestigator.Domain;
namespace IncidentInvestigator.Application.Features.Investigations.GetEvidence;

public sealed record GetEvidenceQuery(Guid InvestigationId);