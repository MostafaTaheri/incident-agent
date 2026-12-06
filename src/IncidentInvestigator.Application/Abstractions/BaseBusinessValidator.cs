using IncidentInvestigator.Application.Exceptions;

namespace IncidentInvestigator.Application.Abstractions;

/// <summary>
/// Collects business-rule violations. <see cref="AssertValidationAsync"/> throws the first one and lists the messages
/// of the others in its <see cref="BaseException.Details"/>.
/// </summary>
public abstract class BaseBusinessValidator : IBusinessValidator
{
    public abstract Task<List<BusinessException>> ValidateAsync();

    public async Task AssertValidationAsync()
    {
        var exceptions = await ValidateAsync();
        if (exceptions.Count == 0) return;
        var first = exceptions[0];
        if (exceptions.Count > 1) first.SetDetails(exceptions.Select(e => e.Message).ToList());
        throw first;
    }
}
