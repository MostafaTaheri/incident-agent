using IncidentInvestigator.Domain.Exceptions;

namespace IncidentInvestigator.Domain.Abstractions;

public interface IBusinessRule
{
    bool IsBroken();
    Task<bool> IsBrokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(IsBroken());
    BaseException GetRelatedException();
}