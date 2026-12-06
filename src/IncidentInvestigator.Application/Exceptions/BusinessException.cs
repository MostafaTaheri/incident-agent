namespace IncidentInvestigator.Application.Exceptions;

/// <summary>A request broke a business rule (client error).</summary>
public abstract class BusinessException(string code, string message, IReadOnlyList<string>? details = null)
    : BaseException("Business-" + code, message, details);
