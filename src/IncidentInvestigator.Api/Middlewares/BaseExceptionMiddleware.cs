namespace IncidentInvestigator.Api.Middlewares;

/// <summary>Wraps the rest of the pipeline in a try/catch and logs what it catches; subclasses write the response.</summary>
public abstract class BaseExceptionMiddleware(ILogger logger) : IMiddleware
{
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !context.RequestAborted.IsCancellationRequested)
        {
            logger.Log(LogLevelFor(ex), ex, "Request {Method} {Path} failed", context.Request.Method, context.Request.Path);
            await HandleExceptionAsync(context, ex);
        }
        catch (OperationCanceledException)
        {
            context.Response.StatusCode = 499; // client closed the request
        }
    }

    protected virtual LogLevel LogLevelFor(Exception exception) => LogLevel.Error;

    protected abstract Task HandleExceptionAsync(HttpContext context, Exception exception);
}
