using IncidentInvestigator.Domain.Exceptions;
using IncidentInvestigator.Domain.Investigations.Enums;

namespace IncidentInvestigator.Domain.Investigations;

public abstract class BaseInvestigationException(string code, string message, List<string>? details = null)
    : DomainException($"{nameof(Investigation)}-{code}", message, details ?? []);

public class InvestigationArgumentException(string message, string? parameterName = null)
    : BaseInvestigationException("101", message, parameterName is null ? [] : [parameterName]);

public class InvestigationInvalidOperationException(string message, string code = "102")
    : BaseInvestigationException(code, message);

public sealed class InvalidInvestigationTransitionException(InvestigationStatus from, InvestigationStatus to)
    : InvestigationInvalidOperationException($"Invalid investigation transition {from} -> {to}.", "103")
{
    public InvestigationStatus From { get; } = from;
    public InvestigationStatus To { get; } = to;
}
