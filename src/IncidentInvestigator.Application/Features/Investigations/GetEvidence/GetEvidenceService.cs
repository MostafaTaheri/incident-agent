using IncidentInvestigator.Domain;
using IncidentInvestigator.Application.Features.Investigations.Exceptions;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Investigations;
using MapsterMapper;

namespace IncidentInvestigator.Application.Features.Investigations.GetEvidence;

public sealed class GetEvidenceService(IInvestigationRepository investigations, IEvidenceRepository evidence, IMapper mapper) : IGetEvidenceService
{
    public async Task<GetEvidenceResult> GetEvidenceAsync(GetEvidenceQuery query, CancellationToken cancellationToken = default)
    {
        var id = new InvestigationId(query.InvestigationId);
        if (await investigations.GetAsync(id, cancellationToken) is null) throw new InvestigationNotFoundException(query.InvestigationId);
        var list = await evidence.ListAsync(id, cancellationToken);
        return new GetEvidenceResult(mapper.Map<List<EvidenceItem>>(list));
    }
}
