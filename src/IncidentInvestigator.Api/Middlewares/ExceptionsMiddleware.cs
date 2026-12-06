using System.Text.Json;
using IncidentInvestigator.Api.Models.Responses.Abstractions;
using IncidentInvestigator.Application.Exceptions;
using AppBase = IncidentInvestigator.Application.Exceptions.BaseException;
using DomainBase = IncidentInvestigator.Domain.Exceptions.BaseException;

namespace IncidentInvestigator.Api.Middlewares;

/// <summary>Maps exceptions to the <see cref="GeneralResponse"/> envelope. The HTTP status is decided here, not in Application.</summary>
public sealed class ExceptionsMiddleware(ILogger<ExceptionsMiddleware> logger) : BaseExceptionMiddleware(logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected override LogLevel LogLevelFor(Exception exception) =>
        exception is AppBase or DomainBase or BadHttpRequestException ? LogLevel.Information : LogLevel.Error;

    protected override Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        (int status, string code, string message, IReadOnlyList<string> details) = exception switch
        {
            NotFoundException e => (StatusCodes.Status404NotFound, e.Code, e.Message, e.Details),
            ConflictException e => (StatusCodes.Status409Conflict, e.Code, e.Message, e.Details),
            PermissionDeniedException e => (StatusCodes.Status403Forbidden, e.Code, e.Message, e.Details),
            AppBase e => (StatusCodes.Status400BadRequest, e.Code, e.Message, e.Details),
            DomainBase e => (StatusCodes.Status400BadRequest, e.Code, e.Message, e.Details),
            BadHttpRequestException e => (StatusCodes.Status400BadRequest, "ValidationError", "The request is malformed.", [e.Message]),
            _ => (StatusCodes.Status500InternalServerError, "Exception", "An unexpected error occurred.", [])
        };
        return WriteAsync(context, status, code, message, details);
    }

    internal static Task WriteAsync(HttpContext context, int status, string code, string message, IReadOnlyList<string> details)
    {
        if (context.Response.HasStarted) return Task.CompletedTask;
        context.Response.Clear(); // drops headers set earlier, so the correlation id is re-applied below
        context.Response.StatusCode = status;
        if (context.Items.TryGetValue(CorrelationIdMiddleware.HeaderName, out var id) && id is string correlationId)
        {
            context.Response.Headers[CorrelationIdMiddleware.HeaderName] = correlationId;
            details = [.. details, $"CorrelationId: {correlationId}"];
        }
        return context.Response.WriteAsJsonAsync(GeneralResponse.Fail(code, message, details), Json);
    }
}
