using IncidentInvestigator.Domain;
using IncidentInvestigator.Application.Features.Investigations.Exceptions;
using IncidentInvestigator.Domain.Investigations;
using MapsterMapper;

namespace IncidentInvestigator.Application.Features.Investigations.GetInvestigation;

public sealed class GetInvestigationService(IInvestigationRepository repository, IMapper mapper) : IGetInvestigationService
{
    public async Task<InvestigationResult> GetInvestigationAsync(GetInvestigationQuery query, CancellationToken cancellationToken = default) =>
        await repository.GetAsync(new InvestigationId(query.Id), cancellationToken) is { } inv
            ? mapper.Map<InvestigationResult>(inv)
            : throw new InvestigationNotFoundException(query.Id);
}
