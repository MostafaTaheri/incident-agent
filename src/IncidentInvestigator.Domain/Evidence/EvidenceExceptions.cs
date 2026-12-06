using IncidentInvestigator.Domain.Exceptions;

namespace IncidentInvestigator.Domain.Evidence;

public abstract class BaseEvidenceException(string code, string message, List<string>? details = null)
    : DomainException($"{nameof(Evidence)}-{code}", message, details ?? []);

public sealed class EvidenceArgumentException(string message, string? parameterName = null)
    : BaseEvidenceException("101", message, parameterName is null ? [] : [parameterName]);
