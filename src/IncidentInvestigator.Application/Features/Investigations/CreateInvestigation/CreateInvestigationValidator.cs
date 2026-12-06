using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Application.Exceptions;
using IncidentInvestigator.Application.Features.Investigations.Exceptions;
using IncidentInvestigator.Application.Policies;

namespace IncidentInvestigator.Application.Features.Investigations.CreateInvestigation;

public sealed class CreateInvestigationValidator(
    CreateInvestigationCommand command, InvestigationExecutionPolicy policy, DateTimeOffset now, DateTimeOffset from, DateTimeOffset to)
    : BaseBusinessValidator
{
    public override Task<List<BusinessException>> ValidateAsync()
    {
        var exceptions = new List<BusinessException>();
        if (string.IsNullOrWhiteSpace(command.Title)) exceptions.Add(new InvestigationTitleRequiredException());
        if (string.IsNullOrWhiteSpace(command.ServiceName)) exceptions.Add(new ServiceNameRequiredException());
        if (string.IsNullOrWhiteSpace(command.Environment)) exceptions.Add(new EnvironmentRequiredException());
        else if (!policy.AllowedEnvironments.Contains(command.Environment, StringComparer.OrdinalIgnoreCase))
            exceptions.Add(new EnvironmentNotAllowedException(command.Environment));

        if (to <= from) exceptions.Add(new TimeRangeInvalidException());
        else if (to - from > policy.MaxTimeRange) exceptions.Add(new TimeRangeTooLongException(policy.MaxTimeRange));
        if (to > now + policy.MaxFutureSkew) exceptions.Add(new TimeRangeInFutureException());
        return Task.FromResult(exceptions);
    }
}
