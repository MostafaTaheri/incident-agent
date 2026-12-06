using IncidentInvestigator.Domain;
using IncidentInvestigator.Application.Features.Investigations.Exceptions;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using MapsterMapper;

namespace IncidentInvestigator.Application.Features.Investigations.GetHypotheses;

public sealed class GetHypothesesService(IInvestigationRepository investigations, IHypothesisRepository hypotheses, IMapper mapper) : IGetHypothesesService
{
    public async Task<GetHypothesesResult> GetHypothesesAsync(GetHypothesesQuery query, CancellationToken cancellationToken = default)
    {
        var id = new InvestigationId(query.InvestigationId);
        if (await investigations.GetAsync(id, cancellationToken) is null) throw new InvestigationNotFoundException(query.InvestigationId);
        var list = await hypotheses.ListAsync(id, cancellationToken);
        return new GetHypothesesResult(mapper.Map<List<HypothesisItem>>(list));
    }
}
