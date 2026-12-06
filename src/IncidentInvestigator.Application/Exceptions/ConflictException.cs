namespace IncidentInvestigator.Application.Exceptions;

/// <summary>The request is valid but conflicts with the current state of the resource.</summary>
public abstract class ConflictException(string code, string message) : BaseException("Conflict-" + code, message);
