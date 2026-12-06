namespace IncidentInvestigator.Application.Exceptions;

/// <summary>The caller is authenticated but not allowed to perform the operation.</summary>
public class PermissionDeniedException(string message = "Permission denied.") : BaseException("PermissionDenied", message);
