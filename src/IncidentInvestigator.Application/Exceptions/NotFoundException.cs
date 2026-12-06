namespace IncidentInvestigator.Application.Exceptions;

/// <summary>The addressed resource does not exist.</summary>
public abstract class NotFoundException(string code, string message) : BaseException("NotFound-" + code, message);
