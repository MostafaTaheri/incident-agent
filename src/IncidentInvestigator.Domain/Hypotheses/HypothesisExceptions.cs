using IncidentInvestigator.Domain.Exceptions;

namespace IncidentInvestigator.Domain.Hypotheses;

public abstract class BaseHypothesisException(string code, string message, List<string>? details = null)
    : DomainException($"{nameof(Hypothesis)}-{code}", message, details ?? []);

public sealed class HypothesisArgumentException(string message, string? parameterName = null)
    : BaseHypothesisException("101", message, parameterName is null ? [] : [parameterName]);

public sealed class HypothesisInvalidOperationException(string message)
    : BaseHypothesisException("102", message);
