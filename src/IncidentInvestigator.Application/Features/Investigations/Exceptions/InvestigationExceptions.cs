using IncidentInvestigator.Application.Exceptions;

namespace IncidentInvestigator.Application.Features.Investigations.Exceptions;

public abstract class InvestigationBusinessException(string code, string message) : BusinessException(code, message);

public sealed class InvestigationTitleRequiredException() : InvestigationBusinessException("InvestigationTitleRequired", "title is required");
public sealed class ServiceNameRequiredException() : InvestigationBusinessException("ServiceNameRequired", "serviceName is required");
public sealed class EnvironmentRequiredException() : InvestigationBusinessException("EnvironmentRequired", "environment is required");
public sealed class EnvironmentNotAllowedException(string environment)
    : InvestigationBusinessException("EnvironmentNotAllowed", $"environment '{environment}' is not allowed");
public sealed class TimeRangeInvalidException() : InvestigationBusinessException("TimeRangeInvalid", "time range end must be after start");
public sealed class TimeRangeTooLongException(TimeSpan max) : InvestigationBusinessException("TimeRangeTooLong", $"time range must not exceed {max}");
public sealed class TimeRangeInFutureException() : InvestigationBusinessException("TimeRangeInFuture", "time range must not be in the future");

public sealed class InvestigationNotFoundException(Guid id) : NotFoundException("InvestigationNotFound", $"Investigation {id:N} was not found.");
public sealed class ReportNotFoundException() : NotFoundException("ReportNotFound", "No report exists for this investigation.");

public sealed class InvestigationNotFinishedException(string status)
    : ConflictException("InvestigationNotFinished", $"The investigation is still {status}; the report is not ready yet.");
public sealed class InvestigationAlreadyFinishedException(string status)
    : ConflictException("InvestigationAlreadyFinished", $"The investigation is already {status}.");
